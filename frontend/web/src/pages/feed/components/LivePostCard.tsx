import { useCallback, useEffect, useMemo, useRef, useState, type ReactNode } from 'react'
import { createPortal } from 'react-dom'
import { Link } from 'react-router-dom'
import { useQuery, useQueryClient, type InfiniteData } from '@tanstack/react-query'
import { ApiError } from '../../../api/client'
import { friendsApi } from '../../../api/friends'
import { postsApi } from '../../../api/posts'
import type { Comment, CommentAuthor, MediaAccess, Post, PostReaction, SavedPostsPage } from '../../../api/posts'
import { currentProfileQueryKey, resolveProfileImageUrl, usersApi } from '../../../api/users'
import type { UserProfile } from '../../../api/users'
import ReportButton from '../../../shared/components/ReportButton'
import AppDialog from '../../../shared/components/AppDialog'
import AnimatedDeleteButton from '../../../shared/components/AnimatedDeleteButton'
import { formatPostTimestamp } from '../../../shared/formatPostTimestamp'
import TextWithReferences from '../../../shared/components/TextWithReferences'
import { usePreferences } from '../../../preferences'
import ShareDialog from './ShareDialog'
import { getPostBackgroundClass } from './postBackgrounds'
import { CommentComposer, DiscussionList } from './PostDiscussion'
import { reactionChoices } from './reactionChoices'
import type { ReactionType } from './reactionChoices'
import { usePostInteractions } from './usePostInteractions'
import { showToast } from '../../../shared/toastState'
import ReactionPicker from './PostReactionPicker'
import PostActionsMenu from './PostActionsMenu'
import { useDialogFocus } from '../../../shared/useDialogFocus'
import PostLightboxMedia from './PostLightboxMedia'
import { clampMediaIndex, getSelectedMediaIndex, isEditableTarget } from './postPhotoLightbox'

interface LivePostCardProps {
  post: Post
  author?: UserProfile
  group?: { id: string; name: string }
  currentUserId: string
  onPostUpdated?: (post: Post) => void
  onPostDeleted?: (postId: string) => void
  initialCommentId?: string
  allowProfilePin?: boolean
  postDetailPath?: string
  renderText?: (text: string) => ReactNode
}

function MoreIcon() {
  return <svg viewBox="0 0 24 24" aria-hidden="true" className="h-5 w-5 fill-current"><circle cx="5" cy="12" r="1.7" /><circle cx="12" cy="12" r="1.7" /><circle cx="19" cy="12" r="1.7" /></svg>
}

function GlobeIcon() {
  return <svg viewBox="0 0 24 24" aria-hidden="true" className="h-3.5 w-3.5 fill-none stroke-current" strokeWidth="1.8"><circle cx="12" cy="12" r="8.25" /><path d="M3.9 12h16.2M12 3.75c2.1 2.2 3.1 5 3.1 8.25S14.1 18.05 12 20.25C9.9 18.05 8.9 15.25 8.9 12S9.9 5.95 12 3.75Z" /></svg>
}

function FriendsIcon() {
  return <svg viewBox="0 0 24 24" aria-hidden="true" className="h-3.5 w-3.5 fill-none stroke-current" strokeWidth="1.8" strokeLinecap="round" strokeLinejoin="round"><circle cx="9" cy="8" r="3" /><path d="M3.75 20.25c.5-3.25 2.33-5 5.25-5s4.75 1.75 5.25 5M16.25 5.5a2.75 2.75 0 0 1 0 5.5M17 15.4c1.8.38 2.95 1.9 3.25 4.1" /></svg>
}

function LockIcon() {
  return <svg viewBox="0 0 24 24" aria-hidden="true" className="h-3.5 w-3.5 fill-none stroke-current" strokeWidth="1.8" strokeLinecap="round" strokeLinejoin="round"><rect x="5.25" y="10" width="13.5" height="10" rx="2" /><path d="M8.25 10V7.5a3.75 3.75 0 0 1 7.5 0V10" /></svg>
}

function PrivacyIcon({ privacy }: { privacy: string }) {
  const normalizedPrivacy = privacy.toLowerCase()
  if (normalizedPrivacy === 'friends') {
    return <span role="img" aria-label="Bạn bè" title="Bạn bè"><FriendsIcon /></span>
  }
  if (normalizedPrivacy === 'onlyme' || normalizedPrivacy === 'only me') {
    return <span role="img" aria-label="Chỉ mình tôi" title="Chỉ mình tôi"><LockIcon /></span>
  }
  return <span role="img" aria-label="Công khai" title="Công khai"><GlobeIcon /></span>
}

function ReactionSummary({ reactionCounts, onClick }: { reactionCounts: Record<string, number>; onClick: () => void }) {
  const reactions = reactionChoices.filter(({ type }) => (reactionCounts[type] ?? 0) > 0)
  const total = Object.values(reactionCounts).reduce((sum, count) => sum + count, 0)

  if (total === 0) return null

  return <button type="button" onClick={onClick} className="flex items-center gap-1.5 rounded border-0 bg-transparent p-0 text-[13px] text-text-muted hover:underline" aria-label={`Xem ${total} cảm xúc`}>
    <span className="flex -space-x-1.5 text-base leading-none" aria-hidden="true">
      {reactions.slice(0, 3).map(({ type, icon }) => <span key={type}>{icon}</span>)}
    </span>
    <span key={total} className="post-count">{total}</span>
  </button>
}

interface ReactionDialogProps {
  postId: string
  reactionCounts: Record<string, number>
  onClose: () => void
}

function ReactionDialog({ postId, reactionCounts, onClose }: ReactionDialogProps) {
  const dialogRef = useRef<HTMLElement>(null)
  useDialogFocus(true, dialogRef, onClose)
  const pageSize = 20
  const [filter, setFilter] = useState<ReactionType | 'all'>('all')
  const [reactions, setReactions] = useState<PostReaction[]>([])
  const [isLoading, setIsLoading] = useState(true)
  const [isLoadingMore, setIsLoadingMore] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const [loadMoreError, setLoadMoreError] = useState<string | null>(null)
  const [reactionTotal, setReactionTotal] = useState(0)
  const [requestingUserIds, setRequestingUserIds] = useState<string[]>([])
  const friendRequestsRef = useRef(new Set<string>())
  const pageRequestRef = useRef(0)
  const requestGenerationRef = useRef(0)
  const mountedRef = useRef(false)
  const total = Object.values(reactionCounts).reduce((sum, count) => sum + count, 0)

  const chooseFilter = (nextFilter: ReactionType | 'all') => {
    if (nextFilter === filter) return
    requestGenerationRef.current += 1
    pageRequestRef.current = 0
    setIsLoadingMore(false)
    setIsLoading(true)
    setError(null)
    setLoadMoreError(null)
    setReactions([])
    setReactionTotal(0)
    setFilter(nextFilter)
  }

  useEffect(() => {
    mountedRef.current = true
    return () => { mountedRef.current = false; requestGenerationRef.current += 1 }
  }, [])

  useEffect(() => {
    let isActive = true
    void postsApi.getReactions(postId, filter === 'all' ? undefined : filter, 0, pageSize)
      .then((page) => {
        if (!isActive) return
        setReactions(page.items)
        setReactionTotal(page.total)
      })
      .catch((requestError: unknown) => {
        if (isActive) setError(requestError instanceof ApiError ? requestError.message : 'Không thể tải danh sách cảm xúc.')
      })
      .finally(() => {
        if (isActive) setIsLoading(false)
      })
    return () => { isActive = false }
  }, [filter, postId])

  const loadMore = async () => {
    if (pageRequestRef.current || reactions.length >= reactionTotal) return

    const generation = requestGenerationRef.current
    const token = generation + 1
    pageRequestRef.current = token
    setIsLoadingMore(true)
    setLoadMoreError(null)
    try {
      const page = await postsApi.getReactions(postId, filter === 'all' ? undefined : filter, reactions.length, pageSize)
      if (!mountedRef.current || requestGenerationRef.current !== generation) return
      setReactions((current) => {
        const existingUserIds = new Set(current.map((reaction) => reaction.userId))
        return [...current, ...page.items.filter((reaction) => !existingUserIds.has(reaction.userId))]
      })
      setReactionTotal(page.total)
    } catch (requestError) {
      if (mountedRef.current && requestGenerationRef.current === generation) setLoadMoreError(requestError instanceof ApiError ? requestError.message : 'Không thể tải thêm cảm xúc.')
    } finally {
      if (pageRequestRef.current === token) pageRequestRef.current = 0
      if (mountedRef.current && requestGenerationRef.current === generation) setIsLoadingMore(false)
    }
  }

  const runFriendAction = async (
    userId: string,
    action: () => Promise<Pick<PostReaction, 'relationshipStatus' | 'relationshipRequestId'>>,
    fallbackError: string,
  ) => {
    if (friendRequestsRef.current.has(userId)) return
    friendRequestsRef.current.add(userId)
    setRequestingUserIds([...friendRequestsRef.current])
    try {
      const nextRelationship = await action()
      if (!mountedRef.current) return
      setReactions((current) => current.map((reaction) => reaction.userId === userId
        ? { ...reaction, ...nextRelationship }
        : reaction))
    } catch (requestError) {
      showToast(requestError instanceof ApiError ? requestError.message : fallbackError)
    } finally {
      friendRequestsRef.current.delete(userId)
      if (mountedRef.current) setRequestingUserIds([...friendRequestsRef.current])
    }
  }

  const sendFriendRequest = (userId: string) => runFriendAction(
    userId,
    async () => {
      const request = await friendsApi.sendRequest(userId)
      return { relationshipStatus: 'request_sent', relationshipRequestId: request.id }
    },
    'Không thể gửi lời mời kết bạn.',
  )

  const cancelFriendRequest = (userId: string, requestId: string) => runFriendAction(
    userId,
    async () => {
      await friendsApi.cancelRequest(requestId)
      return { relationshipStatus: 'none', relationshipRequestId: null }
    },
    'Không thể hủy lời mời kết bạn.',
  )

  const acceptFriendRequest = (userId: string, requestId: string) => runFriendAction(
    userId,
    async () => {
      await friendsApi.acceptRequest(requestId)
      return { relationshipStatus: 'friends', relationshipRequestId: null }
    },
    'Không thể chấp nhận lời mời kết bạn.',
  )

  const declineFriendRequest = (userId: string, requestId: string) => runFriendAction(
    userId,
    async () => {
      await friendsApi.declineRequest(requestId)
      return { relationshipStatus: 'none', relationshipRequestId: null }
    },
    'Không thể từ chối lời mời kết bạn.',
  )

  const renderRelationshipAction = (reaction: PostReaction) => {
    const isBusy = requestingUserIds.includes(reaction.userId)
    switch (reaction.relationshipStatus) {
      case 'none':
        return (
          <button type="button" onClick={() => void sendFriendRequest(reaction.userId)} disabled={isBusy} className="shrink-0 rounded-lg border-0 bg-surface-2 px-3 py-1.5 text-xs font-bold text-text hover:bg-surface-hover disabled:cursor-wait disabled:opacity-70">
            {isBusy ? 'Đang gửi…' : 'Thêm bạn bè'}
          </button>
        )
      case 'request_sent':
        return reaction.relationshipRequestId ? (
          <button type="button" onClick={() => void cancelFriendRequest(reaction.userId, reaction.relationshipRequestId!)} disabled={isBusy} className="shrink-0 rounded-lg border-0 bg-surface-2 px-3 py-1.5 text-xs font-bold text-text hover:bg-surface-hover disabled:cursor-wait disabled:opacity-70">
            {isBusy ? 'Đang hủy…' : 'Hủy lời mời'}
          </button>
        ) : (
          <span className="shrink-0 rounded-lg bg-surface-2 px-3 py-1.5 text-xs font-semibold text-text-muted">Đã gửi lời mời</span>
        )
      case 'request_received':
        return reaction.relationshipRequestId ? (
          <div className="flex shrink-0 items-center gap-1.5">
            <button type="button" onClick={() => void acceptFriendRequest(reaction.userId, reaction.relationshipRequestId!)} disabled={isBusy} className="rounded-lg border-0 bg-primary px-3 py-1.5 text-xs font-bold text-white hover:opacity-90 disabled:cursor-wait disabled:opacity-70">
              {isBusy ? 'Đang xử lý…' : 'Chấp nhận'}
            </button>
            <button type="button" onClick={() => void declineFriendRequest(reaction.userId, reaction.relationshipRequestId!)} disabled={isBusy} className="rounded-lg border-0 bg-surface-2 px-3 py-1.5 text-xs font-bold text-text hover:bg-surface-hover disabled:cursor-wait disabled:opacity-70">
              Từ chối
            </button>
          </div>
        ) : (
          <span className="shrink-0 rounded-lg bg-surface-2 px-3 py-1.5 text-xs font-semibold text-text-muted">Chờ phản hồi</span>
        )
      case 'friends':
        return <span className="shrink-0 rounded-lg bg-surface-2 px-3 py-1.5 text-xs font-semibold text-text-muted">Bạn bè</span>
      default:
        return null
    }
  }

  return createPortal(
    <div className="fixed inset-0 z-[70] flex items-center justify-center bg-black/70 p-3 backdrop-blur-[2px]" role="presentation" onMouseDown={onClose}>
      <section ref={dialogRef} tabIndex={-1} role="dialog" aria-modal="true" aria-label="Người đã bày tỏ cảm xúc" onMouseDown={(event) => event.stopPropagation()} className="post-discussion-enter flex max-h-[min(80vh,620px)] w-full max-w-[540px] flex-col overflow-hidden rounded-2xl border border-border bg-surface shadow-2xl">
        <header className="relative border-b border-border px-4 pb-3 pt-4">
          <h2 className="text-center text-[17px] font-bold text-text">Cảm xúc</h2>
          <button type="button" onClick={onClose} aria-label="Đóng" className="absolute right-3 top-3 grid h-9 w-9 place-items-center rounded-full border-0 bg-surface-2 text-2xl leading-none text-text-muted hover:bg-surface-hover hover:text-text">×</button>
          <nav className="mt-3 flex gap-1 overflow-x-auto" aria-label="Lọc cảm xúc">
            <button type="button" onClick={() => chooseFilter('all')} className={`shrink-0 border-b-2 px-3 py-2 text-sm font-semibold ${filter === 'all' ? 'border-primary text-primary' : 'border-transparent text-text-muted hover:text-text'}`}>Tất cả <span className="text-xs">{total}</span></button>
            {reactionChoices.filter(({ type }) => (reactionCounts[type] ?? 0) > 0).map(({ type, icon, label }) => <button key={type} type="button" onClick={() => chooseFilter(type)} aria-label={label} className={`shrink-0 border-b-2 px-3 py-2 text-sm font-semibold ${filter === type ? 'border-primary text-primary' : 'border-transparent text-text-muted hover:text-text'}`}><span className="text-base leading-none">{icon}</span> <span className="text-xs">{reactionCounts[type]}</span></button>)}
          </nav>
        </header>
        <div className="min-h-0 flex-1 overflow-y-auto px-3 py-2">
          {isLoading && <p className="p-4 text-center text-sm text-text-muted">Đang tải cảm xúc…</p>}
          {error && <p className="p-4 text-center text-sm text-[#ff8a9b]">{error}</p>}
          {!isLoading && !error && reactions.length === 0 && <p className="p-4 text-center text-sm text-text-muted">Chưa có cảm xúc nào.</p>}
          {!isLoading && reactions.map((reaction) => {
            const choice = reactionChoices.find(({ type }) => type === reaction.type)
            return <div key={reaction.userId} className="flex items-center gap-3 rounded-xl px-2 py-2.5 hover:bg-surface-2">
              <Link to={`/profile/${reaction.userId}`} onClick={onClose} className="flex min-w-0 flex-1 items-center gap-3 no-underline">
              <div className="flex h-11 w-11 shrink-0 items-center justify-center overflow-hidden rounded-full bg-primary text-sm font-bold text-white">
                {reaction.avatarUrl ? <img src={resolveProfileImageUrl(reaction.avatarUrl)} alt="" className="h-full w-full object-cover" /> : reaction.displayName.slice(0, 2).toUpperCase()}
              </div>
              <span className="min-w-0 flex-1 truncate font-semibold text-text">{reaction.displayName}</span>
              </Link>
              {renderRelationshipAction(reaction)}
              {choice && <span className="shrink-0 text-xl" aria-label={choice.label}>{choice.icon}</span>}
            </div>
          })}
          {!isLoading && reactions.length > 0 && reactions.length < reactionTotal && <div className="p-2 text-center">
            {loadMoreError && <p className="mb-2 text-sm text-[#ff8a9b]">{loadMoreError}</p>}
            <button type="button" onClick={() => void loadMore()} disabled={isLoadingMore} className="rounded-lg border border-border bg-surface-2 px-4 py-2 text-sm font-semibold text-text hover:bg-surface-hover disabled:cursor-wait disabled:opacity-70">{isLoadingMore ? 'Đang tải…' : 'Xem thêm'}</button>
          </div>}
        </div>
      </section>
    </div>,
    document.body,
  )
}

function CommentIcon() {
  return <svg viewBox="0 0 24 24" aria-hidden="true" className="h-5 w-5 fill-none stroke-current" strokeWidth="1.9" strokeLinecap="round" strokeLinejoin="round"><path d="M20.25 11.5a7.75 7.75 0 0 1-8.1 7.74 8.55 8.55 0 0 1-3.1-.62L4 20l1.38-4.08A7.7 7.7 0 1 1 20.25 11.5Z" /></svg>
}

function ShareIcon() {
  return <svg viewBox="0 0 24 24" aria-hidden="true" className="h-5 w-5 fill-none stroke-current" strokeWidth="1.9" strokeLinecap="round" strokeLinejoin="round"><path d="m12 15 4-4-4-4M4 18.5v-1.1c0-3.55 2.85-6.4 6.4-6.4H16" /></svg>
}

function BookmarkIcon() {
  return <svg viewBox="0 0 24 24" aria-hidden="true" className="h-4.5 w-4.5 fill-none stroke-current" strokeWidth="1.9" strokeLinecap="round" strokeLinejoin="round"><path d="M6.5 3.75h11a1.75 1.75 0 0 1 1.75 1.75v14.75L12 16.4l-7.25 3.85V5.5A1.75 1.75 0 0 1 6.5 3.75Z" /></svg>
}

function PinIcon() {
  return <svg viewBox="0 0 24 24" aria-hidden="true" className="h-4.5 w-4.5 fill-none stroke-current" strokeWidth="1.9" strokeLinecap="round" strokeLinejoin="round"><path d="m14.2 3.8 6 6-2.1 2.1-1.55-.5-4.2 4.2.55 4.1-1.15 1.15-3.7-5.1-5.1-3.7 1.15-1.15 4.1.55 4.2-4.2-.5-2.1Z" /><path d="m8.1 15.75-4.75 4.75" /></svg>
}

function EditIcon() {
  return <svg viewBox="0 0 24 24" aria-hidden="true" className="h-4.5 w-4.5 fill-none stroke-current" strokeWidth="1.9" strokeLinecap="round" strokeLinejoin="round"><path d="m4 20 4.1-1 10.4-10.4a2.1 2.1 0 0 0-3-3L5.1 16 4 20Z" /><path d="m13.9 7.1 3 3" /></svg>
}

function TrashIcon() {
  return <svg viewBox="0 0 24 24" aria-hidden="true" className="h-4.5 w-4.5 fill-none stroke-current" strokeWidth="1.9" strokeLinecap="round" strokeLinejoin="round"><path d="M4.5 7.25h15M9.25 3.75h5.5l.75 3.5h-7l.75-3.5ZM6.5 7.25l.8 12h9.4l.8-12M10 11v4.5M14 11v4.5" /></svg>
}

function PostContent({ post, renderText }: { post: Post; renderText?: LivePostCardProps['renderText'] }) {
  const [expandedContent, setExpandedContent] = useState<string | null>(null)
  const [isTextBackgroundExpanded, setIsTextBackgroundExpanded] = useState(false)
  const [hasTextBackgroundOverflow, setHasTextBackgroundOverflow] = useState(false)
  const textBackgroundContentRef = useRef<HTMLDivElement>(null)
  const textBackgroundClass = getPostBackgroundClass(post.textBackground)
  const contentLines = post.content.split('\n')
  const previewContent = Array.from(contentLines.slice(0, 5).join('\n')).slice(0, 200).join('').trimEnd()
  const canExpandContent = previewContent.length < post.content.trimEnd().length
  const isContentExpanded = expandedContent === post.content

  useEffect(() => {
    const content = textBackgroundContentRef.current
    const text = content?.firstElementChild as HTMLElement | null
    const measure = () => {
      setIsTextBackgroundExpanded(false)
      setHasTextBackgroundOverflow(Boolean(textBackgroundClass && text && text.scrollHeight > text.clientHeight + 1))
    }
    const frame = window.requestAnimationFrame(measure)
    return () => window.cancelAnimationFrame(frame)
  }, [post.content, textBackgroundClass])

  if (textBackgroundClass) return (
    <div className={`relative mx-3 mb-3 overflow-hidden rounded-xl text-center ${isTextBackgroundExpanded ? '' : 'aspect-square'} ${textBackgroundClass}`}>
      <div ref={textBackgroundContentRef} className={`grid h-full place-items-center px-7 py-12 ${isTextBackgroundExpanded ? 'pb-4' : 'overflow-hidden'}`}><TextWithReferences content={post.content} mentions={post.mentions} renderText={renderText} className={`whitespace-pre-wrap break-words text-2xl font-bold leading-tight text-white sm:text-3xl ${!isTextBackgroundExpanded ? 'line-clamp-7' : ''}`} /></div>
      {hasTextBackgroundOverflow && <div className={isTextBackgroundExpanded ? 'pb-4' : 'absolute inset-x-0 bottom-0 bg-linear-to-t from-black/45 to-transparent px-4 pb-4 pt-10'}><button type="button" onClick={() => setIsTextBackgroundExpanded((current) => !current)} aria-expanded={isTextBackgroundExpanded} className="rounded-full bg-surface px-4 py-2 text-sm font-bold text-primary shadow-lg hover:underline">{isTextBackgroundExpanded ? 'Ẩn bớt' : '… Xem thêm'}</button></div>}
    </div>
  )

  return (
    <div className="px-4 pb-3 pt-1">
      <TextWithReferences content={canExpandContent && !isContentExpanded ? previewContent : post.content} mentions={post.mentions} renderText={renderText} className="whitespace-pre-wrap break-words text-[15px] leading-[1.45] text-text" />
      {canExpandContent && <button type="button" aria-expanded={isContentExpanded}
        onClick={() => setExpandedContent(isContentExpanded ? null : post.content)}
        className={`${isContentExpanded ? 'mt-1 block' : 'ml-1'} text-[15px] font-semibold text-primary hover:underline`}>
        {isContentExpanded ? 'Ẩn bớt' : '… Xem thêm'}
      </button>}
    </div>
  )
}

export default function LivePostCard({
  post,
  author,
  group,
  currentUserId,
  onPostUpdated,
  onPostDeleted,
  initialCommentId,
  allowProfilePin = false,
  postDetailPath,
  renderText,
}: LivePostCardProps) {
  const { t } = usePreferences()
  const cache = useQueryClient()
  const {
    state: interactionState, discussion, viewerReaction, reactionCounts, reactionVersion,
    comments, commentCount, commentsLoaded, commentsLoading: isLoadingComments,
    commentsLoadingMore: isLoadingMoreComments, commentsError, commentsHasMore,
    commentSubmitting, busyCommentIds,
  } = usePostInteractions(post, currentUserId)
  const [isCommentsDialogOpen, setIsCommentsDialogOpen] = useState(() => Boolean(initialCommentId))
  const [isReactionDialogOpen, setIsReactionDialogOpen] = useState(false)
  const [photoSelection, setPhotoSelection] = useState<{ mediaId: string; index: number } | null>(null)
  const [commentText, setCommentText] = useState('')
  const [replyTarget, setReplyTarget] = useState<Comment | null>(null)
  const [media, setMedia] = useState<MediaAccess[]>([])
  const [failedMediaIds, setFailedMediaIds] = useState<ReadonlySet<string>>(new Set())
  const mediaGenerationRef = useRef(0)
  const pendingMediaRef = useRef(new Set<string>())
  const [isSaved, setIsSaved] = useState(post.viewerHasSaved)
  const [pendingPostAction, setPendingPostAction] = useState<string | null>(null)
  const pendingPostActionRef = useRef<string | null>(null)
  const [isShareOpen, setIsShareOpen] = useState(false)
  const [isMediaVisible, setIsMediaVisible] = useState(() => Boolean(initialCommentId))
  const [editingPostContent, setEditingPostContent] = useState<string | null>(null)
  const [editingPostPrivacy, setEditingPostPrivacy] = useState<string | null>(null)
  const [editingComment, setEditingComment] = useState<Comment | null>(null)
  const [editingCommentContent, setEditingCommentContent] = useState('')
  const [commentPendingDeletion, setCommentPendingDeletion] = useState<Comment | null>(null)
  const [isPostPendingDeletion, setIsPostPendingDeletion] = useState(false)
  const [isDeleteAnimating, setIsDeleteAnimating] = useState(false)
  const postCardRef = useRef<HTMLElement>(null)
  const commentsDialogRef = useRef<HTMLElement>(null)
  const photoDialogRef = useRef<HTMLDivElement>(null)
  const currentMediaIndex = getSelectedMediaIndex(media, photoSelection)
  const isPhotoOpen = currentMediaIndex >= 0
  const closeCommentsDialog = () => setIsCommentsDialogOpen(false)
  const closePhotoViewer = () => setPhotoSelection(null)
  useDialogFocus(isCommentsDialogOpen, commentsDialogRef, closeCommentsDialog)
  useDialogFocus(isPhotoOpen, photoDialogRef, closePhotoViewer)
  const mountedRef = useRef(false)
  const currentDiscussionRef = useRef(discussion)
  const draftVersionRef = useRef(0)
  const replyVersionRef = useRef(0)
  const { data: viewerProfile } = useQuery({
    queryKey: currentProfileQueryKey(currentUserId),
    queryFn: usersApi.getCurrent,
    enabled: isCommentsDialogOpen || isPhotoOpen,
    staleTime: 60_000,
  })
  const commentAuthors = useMemo(() => {
    const authors: Record<string, CommentAuthor> = {}
    comments.forEach((comment) => { if (comment.author) authors[comment.author.userId] = comment.author })
    if (viewerProfile?.userId === currentUserId) {
      authors[currentUserId] = {
        userId: currentUserId, username: '',
        displayName: viewerProfile.displayName, avatarUrl: viewerProfile.avatarUrl,
      }
    }
    return authors
  }, [comments, currentUserId, viewerProfile])
  const isAuthor = post.authorUserId === currentUserId
  const canPinPost = allowProfilePin && isAuthor && post.containerType === 'profile'
  const displayAuthor = post.displayAuthor
  const authorName = displayAuthor?.name ?? author?.displayName ?? t('user')
  const authorAvatarUrl = displayAuthor?.avatarUrl ?? author?.avatarUrl
  const authorDestination = displayAuthor?.type === 'page'
    ? `/pages/${displayAuthor.username}`
    : post.authorUserId ? `/profile/${post.authorUserId}` : '/'
  const postTimestamp = formatPostTimestamp(post.createdAtUtc)
  const currentUserProfile = commentAuthors[currentUserId] ?? (isAuthor ? author : undefined)
  const currentUserName = currentUserProfile?.displayName ?? 'Bạn'
  const replyTargetName = replyTarget ? commentAuthors[replyTarget.authorUserId]?.displayName ?? 'Người dùng' : undefined
  const profileMediaUpdateStatus = post.content === 'đã cập nhật ảnh đại diện.' ||
    post.content === 'đã cập nhật ảnh bìa.'
    ? post.content
    : null
  const canEditPost = isAuthor && !profileMediaUpdateStatus
  const canEditPostPrivacy = canEditPost || Boolean(isAuthor && profileMediaUpdateStatus)

  useEffect(() => {
    if (post.mediaIds.length === 0 || isMediaVisible) return
    const target = postCardRef.current
    if (!target || !('IntersectionObserver' in window)) {
      setIsMediaVisible(true)
      return
    }
    const observer = new IntersectionObserver((entries) => {
      if (!entries.some((entry) => entry.isIntersecting)) return
      setIsMediaVisible(true)
      observer.disconnect()
    }, { rootMargin: '400px 0px' })
    observer.observe(target)
    return () => observer.disconnect()
  }, [isMediaVisible, post.mediaIds.length])

  const loadMedia = useCallback(async (mediaId: string, generation: number) => {
    if (pendingMediaRef.current.has(mediaId)) return
    pendingMediaRef.current.add(mediaId)
    setFailedMediaIds(current => { const next = new Set(current); next.delete(mediaId); return next })
    setMedia(current => current.filter(item => item.mediaId !== mediaId))
    try {
      const item = await postsApi.getMediaAccess(post.id, mediaId)
      if (generation !== mediaGenerationRef.current) return
      setMedia(current => [...current.filter(existing => existing.mediaId !== mediaId), item]
        .sort((a, b) => post.mediaIds.indexOf(a.mediaId) - post.mediaIds.indexOf(b.mediaId)))
    } catch {
      if (generation === mediaGenerationRef.current) setFailedMediaIds(current => new Set(current).add(mediaId))
    } finally {
      if (generation === mediaGenerationRef.current) pendingMediaRef.current.delete(mediaId)
    }
  }, [post.id, post.mediaIds])

  useEffect(() => {
    if (!isMediaVisible) return
    const generation = ++mediaGenerationRef.current
    pendingMediaRef.current.clear()
    void Promise.resolve().then(() => {
      if (generation !== mediaGenerationRef.current) return
      setMedia([])
      setFailedMediaIds(new Set())
      post.mediaIds.forEach(mediaId => void loadMedia(mediaId, generation))
    })
    return () => { mediaGenerationRef.current += 1 }
  }, [isMediaVisible, loadMedia, post.mediaIds])

  useEffect(() => {
    mountedRef.current = true
    return () => { mountedRef.current = false }
  }, [])

  useEffect(() => { currentDiscussionRef.current = discussion }, [discussion])

  useEffect(() => {
    if (!initialCommentId) return
    const timer = window.setTimeout(() => { void discussion.loadComments() }, 0)
    return () => window.clearTimeout(timer)
  }, [initialCommentId, discussion])

  const changeCommentText = (value: string) => {
    draftVersionRef.current += 1
    setCommentText(value)
  }
  const chooseReplyTarget = (comment: Comment | null) => {
    replyVersionRef.current += 1
    setReplyTarget(comment)
  }
  const loadMoreComments = () => discussion.loadComments(true)

  const syncSavedPost = (updated: Post) => {
    cache.setQueryData<InfiniteData<SavedPostsPage>>(['saved-posts', currentUserId], (data) => data && ({
      ...data,
      pages: data.pages.map((page) => ({ ...page, items: page.items
        .filter((item) => item.id !== updated.id || updated.viewerHasSaved)
        .map((item) => item.id === updated.id ? updated : item) })),
    }))
  }
  const publishPostUpdate = (updated: Post) => {
    if (!mountedRef.current) return
    const reaction = interactionState.getSnapshot()
    const next = { ...updated, viewerReaction: reaction.viewerReaction, reactionCounts: reaction.reactionCounts, commentCount: discussion.getSnapshot().commentCount }
    syncSavedPost(next)
    onPostUpdated?.(next)
  }

  const openCommentsDialog = () => {
    postCardRef.current?.querySelectorAll('video').forEach((video) => video.pause())
    setPhotoSelection(null)
    setIsCommentsDialogOpen(true)
    setIsMediaVisible(true)
    void discussion.loadComments()
  }

  const openPhotoViewer = (photo: MediaAccess) => {
    const index = media.findIndex((item) => item.mediaId === photo.mediaId)
    if (index < 0) return
    postCardRef.current?.querySelectorAll('video').forEach((video) => video.pause())
    commentsDialogRef.current?.querySelectorAll('video').forEach((video) => video.pause())
    setPhotoSelection({ mediaId: photo.mediaId, index })
    void discussion.loadComments()
  }

  const closeDiscussion = useCallback(() => {
    setIsCommentsDialogOpen(false)
    setPhotoSelection(null)
  }, [])
  const changeMedia = useCallback((direction: -1 | 1) => {
    setPhotoSelection((selection) => {
      if (selection === null || media.length === 0) return null
      const index = clampMediaIndex(getSelectedMediaIndex(media, selection) + direction, media.length)
      return { index, mediaId: media[index].mediaId }
    })
  }, [media])
  const previousMedia = useCallback(() => changeMedia(-1), [changeMedia])
  const nextMedia = useCallback(() => changeMedia(1), [changeMedia])
  const updateMediaAccess = useCallback((updated: MediaAccess) => {
    setMedia((current) => current.map((item) => item.mediaId === updated.mediaId ? updated : item))
  }, [])

  const toggleDefaultReaction = interactionState.toggleReaction
  const setReaction = interactionState.selectReaction

  const createComment = async (event: React.FormEvent<HTMLFormElement>) => {
    event.preventDefault()
    if (!commentText.trim() || discussion.getSnapshot().commentSubmitting) return
    const submittedText = commentText
    const submittedReply = replyTarget
    const parentCommentId = submittedReply?.parentCommentId ?? submittedReply?.id
    changeCommentText('')
    chooseReplyTarget(null)
    const clearedDraftVersion = draftVersionRef.current
    const clearedReplyVersion = replyVersionRef.current
    const comment = await discussion.createComment(submittedText, {
      userId: currentUserId, username: '',
      displayName: currentUserName, avatarUrl: currentUserProfile?.avatarUrl ?? null,
    }, parentCommentId)
    if (comment || !mountedRef.current || currentDiscussionRef.current !== discussion) return
    // Restore a failed draft only when the user has not started a new one.
    if (draftVersionRef.current === clearedDraftVersion) {
      changeCommentText(submittedText)
      if (replyVersionRef.current === clearedReplyVersion) chooseReplyTarget(submittedReply)
    }
  }

  const saveCommentEdit = async () => {
    if (!editingComment || !editingCommentContent.trim()) return
    const comment = await discussion.updateComment(editingComment.id, editingCommentContent)
    if (comment && mountedRef.current && currentDiscussionRef.current === discussion) {
      setEditingComment(null)
      setEditingCommentContent('')
    }
  }

  const deleteComment = async () => {
    if (!commentPendingDeletion) return false
    const removed = await discussion.deleteComment(commentPendingDeletion.id)
    if (!removed || !mountedRef.current || currentDiscussionRef.current !== discussion) return false
    if (replyTarget?.id === commentPendingDeletion.id || replyTarget?.parentCommentId === commentPendingDeletion.id) chooseReplyTarget(null)
    return true
  }

  const updateCommentReaction = (comment: Comment, type?: ReactionType) => discussion.reactToComment(comment.id, type)

  async function runPostAction<T>(name: string, request: () => Promise<T>, onSuccess: (response: T) => void, fallback: string) {
    if (pendingPostActionRef.current) return false
    pendingPostActionRef.current = name
    setPendingPostAction(name)
    try {
      const response = await request()
      if (!mountedRef.current || currentDiscussionRef.current !== discussion) return false
      onSuccess(response)
      return true
    } catch (requestError) {
      showToast(requestError instanceof ApiError ? requestError.message : fallback, 'error', `post-action:${post.id}`)
      return false
    } finally {
      pendingPostActionRef.current = null
      if (mountedRef.current && currentDiscussionRef.current === discussion) setPendingPostAction(null)
    }
  }

  const savePostEdit = () => {
    if (!editingPostContent?.trim()) return
    return runPostAction('edit', () => postsApi.update(post.id, {
      content: editingPostContent.trim(), privacy: post.privacy, mediaIds: post.mediaIds,
    }), (updated) => { publishPostUpdate(updated); setEditingPostContent(null) }, t('unableEditPost'))
  }

  const savePostPrivacy = () => {
    if (!editingPostPrivacy) return
    return runPostAction('privacy', () => postsApi.update(post.id, {
      content: post.content, privacy: editingPostPrivacy, mediaIds: post.mediaIds,
    }), (updated) => {
      publishPostUpdate(updated)
      setEditingPostPrivacy(null)
      showToast('Đã cập nhật đối tượng xem bài viết.', 'success')
    }, t('unableEditPost'))
  }

  const deletePost = () => runPostAction('delete', () => postsApi.delete(post.id),
    () => { void cache.invalidateQueries({ queryKey: ['saved-posts', currentUserId], refetchType: 'none' }) }, t('unableDeletePost'))

  const savePost = () => {
    const wasSaved = isSaved
    return runPostAction('save', () => wasSaved ? postsApi.removeSaved(post.id) : postsApi.save(post.id), () => {
      setIsSaved(!wasSaved)
      publishPostUpdate({ ...post, viewerHasSaved: !wasSaved })
      if (!wasSaved) void cache.invalidateQueries({ queryKey: ['saved-posts', currentUserId], refetchType: 'none' })
      showToast(wasSaved ? 'Đã bỏ lưu bài viết.' : 'Đã lưu bài viết.', 'success')
    }, 'Không thể cập nhật bài viết đã lưu.')
  }

  const togglePostPin = () => runPostAction('pin', () => post.isPinned ? postsApi.unpin(post.id) : postsApi.pin(post.id), (updated) => {
    publishPostUpdate(updated)
    showToast(updated.isPinned ? 'Đã ghim bài viết trên trang cá nhân.' : 'Đã bỏ ghim bài viết.', 'success')
  }, 'Không thể cập nhật trạng thái ghim bài viết.')

  const timestamp = <time dateTime={post.createdAtUtc} title={postTimestamp.absolute} aria-label={`Đăng lúc ${postTimestamp.absolute}`} className={`min-w-0 truncate rounded-sm hover:text-text focus:outline-none focus:ring-1 focus:ring-primary ${postDetailPath ? '' : 'cursor-help'}`} tabIndex={postDetailPath ? undefined : 0}>{postTimestamp.compact}</time>

  const renderAttribution = (onNavigate?: () => void) => (<>
    <div className="flex h-11 w-11 shrink-0 items-center justify-center overflow-hidden rounded-full bg-primary text-sm font-bold text-white">
      {authorAvatarUrl ? <img src={resolveProfileImageUrl(authorAvatarUrl)} alt="" className="w-full h-full object-cover" /> : authorName.slice(0, 2).toUpperCase()}
    </div>
    <div className="flex-1 min-w-0">
      <div className="flex min-w-0 items-baseline gap-1 text-[15px] leading-5">
        <Link to={authorDestination} onClick={onNavigate} className="max-w-[48%] shrink-0 truncate font-bold text-text no-underline hover:underline">{renderText ? renderText(authorName) : authorName}</Link>
        {profileMediaUpdateStatus && <span className="min-w-0 truncate text-text-muted">{profileMediaUpdateStatus}</span>}
      </div>
      {group && <p className="truncate text-xs leading-4 text-text-muted">{t('inGroup')} <Link to={`/groups/${group.id}`} onClick={onNavigate} className="font-semibold text-primary no-underline hover:underline">{group.name}</Link></p>}
      <p className="flex min-w-0 items-center gap-1 overflow-hidden whitespace-nowrap text-[12px] font-medium leading-4 text-text-muted">
        {postDetailPath ? <Link to={postDetailPath} onClick={onNavigate} className="min-w-0 truncate rounded-sm text-inherit hover:text-text hover:underline focus-visible:outline-2 focus-visible:outline-primary">{timestamp}</Link> : timestamp}
        <span aria-hidden="true" className="text-text-light">·</span>
        <span className="inline-flex shrink-0 items-center text-text-muted"><PrivacyIcon privacy={post.privacy} /></span>
        {post.isPinned && post.containerType === 'profile' && <><span aria-hidden="true" className="text-text-light">·</span><span className="inline-flex shrink-0 items-center gap-1 text-primary"><PinIcon />Đã ghim</span></>}
      </p>
    </div>
  </>)
  const postContent = post.content && !profileMediaUpdateStatus && <PostContent post={post} renderText={renderText} />
  const postMediaGrid = post.mediaIds.length > 0 && (
    <div className="grid grid-cols-6 gap-0.5 overflow-hidden bg-surface-2">
      {post.mediaIds.slice(0, 5).map((mediaId, index, visibleIds) => {
        const single = visibleIds.length === 1
        const threePerRow = visibleIds.length === 3 || (visibleIds.length === 5 && index >= 2)
        const tileClass = single ? 'col-span-6' : threePerRow ? 'col-span-2 aspect-square' : 'col-span-3 aspect-square'
        const remaining = index === visibleIds.length - 1 ? post.mediaIds.length - visibleIds.length : 0
        const item = media.find(entry => entry.mediaId === mediaId)
        if (failedMediaIds.has(mediaId)) return <div key={mediaId} data-media-error={mediaId} role="alert" className={`${tileClass} grid min-h-28 place-content-center gap-2 p-2 text-center text-xs text-text-muted`}>
          <p>{t('postMediaFailed')}</p><button type="button" onClick={() => void loadMedia(mediaId, mediaGenerationRef.current)} className="font-semibold text-primary hover:underline">{t('retry')}</button>
        </div>
        if (!item) return <div key={mediaId} data-media-loading={mediaId} role="status" aria-label={t('postMediaLoading')} className={`${tileClass} min-h-28 bg-surface-2 motion-safe:animate-pulse`} />

        const fail = () => setFailedMediaIds(current => new Set(current).add(mediaId))
        if (single && item.mediaType === 'video') return (
          <video key={mediaId} src={item.url} controls preload="metadata" onError={fail} className="col-span-6 max-h-[760px] w-full bg-black object-contain">{t('browserNoVideo')}</video>
        )

        return (
          <button key={mediaId} type="button" onClick={() => openPhotoViewer(item)}
            aria-label={remaining > 0 ? `Xem thêm ${remaining} tệp đính kèm` : item.mediaType === 'video' ? 'Xem video' : 'Xem ảnh'}
            className={`${tileClass} relative block min-w-0 overflow-hidden border-0 bg-black p-0 focus-visible:z-10 focus-visible:outline-2 focus-visible:outline-primary`}>
            {item.mediaType === 'video' ? (
              <video src={item.url} muted playsInline preload="metadata" onError={fail} className="pointer-events-none block h-full w-full object-cover" />
            ) : (
              <img src={item.url} alt={t('postAttachment')} loading="lazy" decoding="async" onError={fail}
                className={`block w-full ${single ? 'max-h-[760px] object-contain' : 'h-full object-cover'}`} />
            )}
            {remaining > 0 ? (
              <span aria-hidden="true" className="absolute inset-0 grid place-items-center bg-black/55 text-2xl font-bold text-white sm:text-4xl">+{remaining}</span>
            ) : item.mediaType === 'video' && (
              <span aria-hidden="true" className="absolute inset-0 grid place-items-center text-3xl text-white drop-shadow-lg">▶</span>
            )}
          </button>
        )
      })}
    </div>
  )

  return (
    <>
    <article ref={postCardRef} className="overflow-hidden rounded-2xl border border-border bg-surface shadow-sm">
      <header className="relative flex items-center gap-3 px-4 pb-2 pt-3">
        {renderAttribution()}
        <PostActionsMenu label={t('moreOptions')} icon={<MoreIcon />}>
            {canPinPost && <button role="menuitem" type="button" disabled={Boolean(pendingPostAction)} onClick={() => { void togglePostPin() }} className="flex w-full items-center gap-2 rounded-lg px-3 py-2 text-left text-sm font-medium text-text hover:bg-surface-2 disabled:cursor-not-allowed disabled:opacity-60"><PinIcon />{post.isPinned ? 'Bỏ ghim bài viết' : 'Ghim bài viết'}</button>}
            <button role="menuitem" type="button" disabled={Boolean(pendingPostAction)} onClick={() => { void savePost() }} className="flex w-full items-center gap-2 rounded-lg px-3 py-2 text-left text-sm font-medium text-text hover:bg-surface-2 disabled:cursor-not-allowed disabled:opacity-60"><BookmarkIcon />{isSaved ? 'Bỏ lưu bài viết' : 'Lưu bài viết'}</button>
            {isAuthor ? <>
              {canEditPost && <button role="menuitem" type="button" disabled={Boolean(pendingPostAction)} onClick={() => { setEditingPostContent(post.content) }} className="flex w-full items-center gap-2 rounded-lg px-3 py-2 text-left text-sm font-medium text-text hover:bg-surface-2"><EditIcon />Chỉnh sửa bài viết</button>}
              {canEditPostPrivacy && <><button role="menuitem" type="button" disabled={Boolean(pendingPostAction)} onClick={() => { setEditingPostPrivacy(post.privacy) }} className="flex w-full items-center gap-2 rounded-lg px-3 py-2 text-left text-sm font-medium text-text hover:bg-surface-2"><PrivacyIcon privacy={post.privacy} />Chỉnh sửa đối tượng</button><div className="my-1 border-t border-border" /></>}
              <button role="menuitem" type="button" disabled={Boolean(pendingPostAction)} onClick={() => { setIsPostPendingDeletion(true) }} className="flex w-full items-center gap-2 rounded-lg px-3 py-2 text-left text-sm font-medium text-[#ff8a9b] hover:bg-surface-2"><TrashIcon />{t('delete')}</button>
            </> : <ReportButton role="menuitem" targetType="post" targetId={post.id} className="w-full rounded-lg px-3 py-2 text-left text-sm font-medium text-text-muted hover:bg-surface-2 hover:text-[#ff8a9b]" />}
        </PostActionsMenu>
      </header>

      {postContent}
      {postMediaGrid}

      <div className="mx-4 flex min-h-11 items-center justify-between gap-3 border-b border-border text-[13px] text-text-muted">
        <ReactionSummary reactionCounts={reactionCounts} onClick={() => setIsReactionDialogOpen(true)} />
        <span className="flex gap-2"><button type="button" onClick={openCommentsDialog} className="border-0 bg-transparent p-0 text-[13px] text-text-muted hover:underline">{commentCount > 0 ? `${commentCount} ${t('comments')}` : ''}</button>{post.shareCount > 0 && <span>{post.shareCount} lượt chia sẻ</span>}</span>
      </div>
      <div className="mx-2 grid grid-cols-3 gap-1 py-1">
        <ReactionPicker animationVersion={reactionVersion} viewerReaction={viewerReaction} onToggleDefault={() => void toggleDefaultReaction()} onSelect={(type) => void setReaction(type)} />
        <button type="button" onClick={openCommentsDialog} className="flex items-center justify-center gap-2 rounded-lg border-0 bg-transparent py-2 text-sm font-semibold text-text-muted transition-colors hover:bg-surface-2">
          <CommentIcon />{t('comment')}
        </button>
        <button type="button" onClick={() => setIsShareOpen(true)} className="flex items-center justify-center gap-2 rounded-lg border-0 bg-transparent py-2 text-sm font-semibold text-text-muted transition-colors hover:bg-surface-2">
          <ShareIcon />{t('share')}
        </button>
      </div>
      {isShareOpen && <ShareDialog postId={post.id} onClose={() => setIsShareOpen(false)} onShared={() => publishPostUpdate({ ...post, shareCount: post.shareCount + 1 })} />}
    </article>
    {isReactionDialogOpen && <ReactionDialog key={post.id} postId={post.id} reactionCounts={reactionCounts} onClose={() => setIsReactionDialogOpen(false)} />}
    {isCommentsDialogOpen && createPortal(
      <div className="fixed inset-0 z-50 flex items-center justify-center bg-black/75 p-3 backdrop-blur-[2px]" role="presentation" onMouseDown={closeCommentsDialog}>
        <section ref={commentsDialogRef} tabIndex={-1} role="dialog" aria-modal={!isPhotoOpen} aria-labelledby={`comments-dialog-${post.id}`} onMouseDown={(event) => event.stopPropagation()} className="post-discussion-enter flex h-[min(92vh,900px)] w-full max-w-[620px] flex-col overflow-hidden rounded-2xl border border-border bg-surface shadow-2xl">
          <header className="relative flex h-13 shrink-0 items-center justify-center border-b border-border px-14">
            <h2 id={`comments-dialog-${post.id}`} className="truncate text-center text-[17px] font-bold text-text">Bài viết của {authorName}</h2>
            <button type="button" onClick={closeCommentsDialog} aria-label="Đóng bình luận" className="absolute right-3 grid h-9 w-9 place-items-center rounded-full border-0 bg-surface-2 text-2xl leading-none text-text-muted hover:bg-surface-hover hover:text-text">×</button>
          </header>

          <div className="min-h-0 flex-1 overflow-y-auto">
            <div className="border-b border-border">
              <div className="flex items-center gap-3 px-4 pb-2 pt-3">{renderAttribution(closeCommentsDialog)}</div>
              {postContent}
              {postMediaGrid}
              <div className="flex min-h-9 items-center justify-between px-4 py-2 text-[13px] text-text-muted">
                <ReactionSummary reactionCounts={reactionCounts} onClick={() => setIsReactionDialogOpen(true)} />
                <span>{commentCount > 0 ? `${commentCount} ${t('comments')}` : ''}</span>
              </div>
              <div className="grid grid-cols-3 border-t border-border px-2 py-1">
                <ReactionPicker animationVersion={reactionVersion} viewerReaction={viewerReaction} onToggleDefault={() => void toggleDefaultReaction()} onSelect={(type) => void setReaction(type)} />
                <span className="flex items-center justify-center gap-2 py-2 text-sm font-semibold text-text-muted"><CommentIcon />{t('comment')}</span>
                <button type="button" onClick={() => { setIsCommentsDialogOpen(false); setIsShareOpen(true) }} className="flex items-center justify-center gap-2 rounded-lg py-2 text-sm font-semibold text-text-muted hover:bg-surface-2"><ShareIcon />{t('share')}</button>
              </div>
            </div>

            <div className="space-y-4 px-4 py-4">
              <DiscussionList initialCommentId={initialCommentId} comments={comments} commentAuthors={commentAuthors} currentUserId={currentUserId} isLoading={isLoadingComments} isLoadingMore={isLoadingMoreComments} error={!commentsLoaded ? commentsError : null} paginationError={commentsLoaded ? commentsError : null} hasMore={commentsHasMore} loadingLabel={t('loading')} loadMoreLabel={t('loadMoreComments')} editLabel={t('edit')} deleteLabel={t('delete')} onLoadMore={() => void loadMoreComments()} onReply={chooseReplyTarget} onEdit={(comment) => { setEditingComment(comment); setEditingCommentContent(comment.content) }} onDelete={setCommentPendingDeletion} onReact={(comment, type) => void updateCommentReaction(comment, type)} onRemoveReaction={(comment) => void updateCommentReaction(comment)} reactingCommentId={null} busyCommentIds={busyCommentIds} onRetryLoad={() => void discussion.loadComments()} />
            </div>
          </div>

          <CommentComposer currentUserProfile={currentUserProfile} currentUserName={currentUserName} value={commentText} placeholder={replyTargetName ? `Trả lời ${replyTargetName}` : t('writeComment')} sendLabel={t('send')} isSubmitting={commentSubmitting} replyingToName={replyTargetName} onCancelReply={() => chooseReplyTarget(null)} onChange={(event) => changeCommentText(event.target.value)} onSubmit={(event) => void createComment(event)} />
        </section>
      </div>
    , document.body)}
    {isPhotoOpen && createPortal(
      <div ref={photoDialogRef} tabIndex={-1} className="post-discussion-enter fixed inset-0 z-[60] flex flex-col bg-black text-text md:flex-row" role="dialog" aria-modal="true" aria-label="Xem ảnh" onKeyDown={(event) => {
        if (event.defaultPrevented || event.altKey || event.ctrlKey || event.metaKey || event.shiftKey || isEditableTarget(event.target)) return
        const target = event.target
        // Menus and nested dialogs live in portals; their arrow keys belong to them.
        if (!(target instanceof Element) || !event.currentTarget.contains(target) || target.closest('video, [role="menu"], [role="slider"]')) return
        if (event.key === 'ArrowLeft') { event.preventDefault(); previousMedia() }
        else if (event.key === 'ArrowRight') { event.preventDefault(); nextMedia() }
      }}>
        <PostLightboxMedia postId={post.id} media={media} currentIndex={currentMediaIndex} onPrevious={previousMedia} onNext={nextMedia} onClose={closePhotoViewer} onMediaResolved={updateMediaAccess} altText={t('postAttachment')} />

        <aside data-photo-sidebar className="flex h-[48vh] w-full shrink-0 flex-col border-t border-border bg-surface md:h-full md:w-[390px] md:border-l md:border-t-0">
          <header className="flex items-start gap-3 border-b border-border px-4 py-3">
            <div className="flex h-10 w-10 shrink-0 items-center justify-center overflow-hidden rounded-full bg-primary text-sm font-bold text-white">
              {authorAvatarUrl ? <img src={resolveProfileImageUrl(authorAvatarUrl)} alt="" className="h-full w-full object-cover" /> : authorName.slice(0, 2).toUpperCase()}
            </div>
            <div className="min-w-0 flex-1">
              <div className="flex min-w-0 items-baseline gap-1 text-sm leading-5"><Link to={authorDestination} onClick={closeDiscussion} className="max-w-[48%] shrink-0 truncate font-bold text-text no-underline hover:underline">{authorName}</Link>{profileMediaUpdateStatus && <span className="min-w-0 truncate text-text-muted">{profileMediaUpdateStatus}</span>}</div>
              <time dateTime={post.createdAtUtc} title={postTimestamp.absolute} className="text-xs text-text-muted">{postTimestamp.compact}</time>
              {post.content && !profileMediaUpdateStatus && <TextWithReferences content={post.content} mentions={post.mentions} className="mt-1 text-sm leading-5 text-text whitespace-pre-wrap" />}
            </div>
            <button type="button" onClick={closePhotoViewer} aria-label="Đóng ảnh" className="grid h-8 w-8 shrink-0 place-items-center rounded-full border-0 bg-surface-2 text-xl leading-none text-text-muted hover:bg-surface-hover hover:text-text">×</button>
          </header>

          <div className="flex min-h-9 items-center justify-between border-b border-border px-4 py-2 text-[13px] text-text-muted">
            <ReactionSummary reactionCounts={reactionCounts} onClick={() => setIsReactionDialogOpen(true)} />
            <span>{commentCount > 0 ? `${commentCount} ${t('comments')}` : ''}</span>
          </div>
          <div className="grid grid-cols-3 border-b border-border px-2 py-1">
            <ReactionPicker animationVersion={reactionVersion} viewerReaction={viewerReaction} onToggleDefault={() => void toggleDefaultReaction()} onSelect={(type) => void setReaction(type)} />
            <span className="flex items-center justify-center gap-2 py-2 text-sm font-semibold text-text-muted"><CommentIcon />{t('comment')}</span>
            <button type="button" onClick={() => { closeDiscussion(); setIsShareOpen(true) }} className="flex items-center justify-center gap-2 rounded-lg py-2 text-sm font-semibold text-text-muted hover:bg-surface-2"><ShareIcon />{t('share')}</button>
          </div>

          <div data-photo-sidebar-scroll className="min-h-0 flex-1 overflow-y-auto px-4 py-4">
            <div className="space-y-4"><DiscussionList initialCommentId={initialCommentId} commentAnchorPrefix={isCommentsDialogOpen ? 'photo-comment-' : undefined} comments={comments} commentAuthors={commentAuthors} currentUserId={currentUserId} isLoading={isLoadingComments} isLoadingMore={isLoadingMoreComments} error={!commentsLoaded ? commentsError : null} paginationError={commentsLoaded ? commentsError : null} hasMore={commentsHasMore} loadingLabel={t('loading')} loadMoreLabel={t('loadMoreComments')} editLabel={t('edit')} deleteLabel={t('delete')} onLoadMore={() => void loadMoreComments()} onReply={chooseReplyTarget} onEdit={(comment) => { setEditingComment(comment); setEditingCommentContent(comment.content) }} onDelete={setCommentPendingDeletion} onReact={(comment, type) => void updateCommentReaction(comment, type)} onRemoveReaction={(comment) => void updateCommentReaction(comment)} reactingCommentId={null} busyCommentIds={busyCommentIds} onRetryLoad={() => void discussion.loadComments()} /></div>
          </div>
          <CommentComposer currentUserProfile={currentUserProfile} currentUserName={currentUserName} value={commentText} placeholder={replyTargetName ? `Trả lời ${replyTargetName}` : t('writeComment')} sendLabel={t('send')} isSubmitting={commentSubmitting} replyingToName={replyTargetName} onCancelReply={() => chooseReplyTarget(null)} onChange={(event) => changeCommentText(event.target.value)} onSubmit={(event) => void createComment(event)} />
        </aside>
      </div>
    , document.body)}
    {editingPostContent !== null && <AppDialog title="Chỉnh sửa bài viết" onClose={() => { if (!pendingPostActionRef.current) setEditingPostContent(null) }}>
      <form onSubmit={(event) => { event.preventDefault(); void savePostEdit() }}>
        <label className="mt-4 block text-sm font-semibold text-text">Nội dung bài viết
          <textarea data-dialog-initial-focus disabled={Boolean(pendingPostAction)} value={editingPostContent} onChange={(event) => setEditingPostContent(event.target.value)} maxLength={10_000} rows={6} className="mt-1.5 w-full resize-y rounded-lg border border-border bg-surface-2 p-3 text-sm text-text outline-none focus:border-primary" />
        </label>
        <div className="mt-5 flex justify-end gap-2"><button type="button" disabled={Boolean(pendingPostAction)} onClick={() => setEditingPostContent(null)} className="rounded-lg border-0 bg-surface-2 px-4 py-2 text-sm font-semibold text-text hover:bg-surface-3">Hủy</button><button type="submit" disabled={!editingPostContent.trim() || Boolean(pendingPostAction)} aria-busy={pendingPostAction === 'edit'} className="rounded-lg border-0 bg-primary px-4 py-2 text-sm font-semibold text-white disabled:cursor-not-allowed disabled:opacity-50">Lưu</button></div>
      </form>
    </AppDialog>}
    {editingPostPrivacy !== null && <AppDialog title="Chỉnh sửa đối tượng" onClose={() => { if (!pendingPostActionRef.current) setEditingPostPrivacy(null) }}>
      <form onSubmit={(event) => { event.preventDefault(); void savePostPrivacy() }}>
        <p className="mt-3 text-sm text-text-muted">Chọn những ai có thể xem bài viết này.</p>
        <label className="mt-4 flex cursor-pointer items-center gap-3 rounded-lg border border-border p-3 text-sm text-text hover:bg-surface-2"><input data-dialog-initial-focus type="radio" disabled={Boolean(pendingPostAction)} name={`post-privacy-${post.id}`} value="public" checked={editingPostPrivacy === 'public'} onChange={(event) => setEditingPostPrivacy(event.target.value)} />Công khai</label>
        <label className="mt-2 flex cursor-pointer items-center gap-3 rounded-lg border border-border p-3 text-sm text-text hover:bg-surface-2"><input type="radio" disabled={Boolean(pendingPostAction)} name={`post-privacy-${post.id}`} value="friends" checked={editingPostPrivacy === 'friends'} onChange={(event) => setEditingPostPrivacy(event.target.value)} />Bạn bè</label>
        <label className="mt-2 flex cursor-pointer items-center gap-3 rounded-lg border border-border p-3 text-sm text-text hover:bg-surface-2"><input type="radio" disabled={Boolean(pendingPostAction)} name={`post-privacy-${post.id}`} value="onlyMe" checked={editingPostPrivacy === 'onlyMe'} onChange={(event) => setEditingPostPrivacy(event.target.value)} />Chỉ mình tôi</label>
        <div className="mt-5 flex justify-end gap-2"><button type="button" disabled={Boolean(pendingPostAction)} onClick={() => setEditingPostPrivacy(null)} className="rounded-lg border-0 bg-surface-2 px-4 py-2 text-sm font-semibold text-text hover:bg-surface-3">Hủy</button><button type="submit" disabled={Boolean(pendingPostAction)} aria-busy={pendingPostAction === 'privacy'} className="rounded-lg border-0 bg-primary px-4 py-2 text-sm font-semibold text-white">Lưu</button></div>
      </form>
    </AppDialog>}
    {editingComment && <AppDialog title="Chỉnh sửa bình luận" onClose={() => { if (!busyCommentIds.includes(editingComment.id)) { setEditingComment(null); setEditingCommentContent('') } }}>
      <form onSubmit={(event) => { event.preventDefault(); void saveCommentEdit() }}>
        <label className="mt-4 block text-sm font-semibold text-text">Nội dung bình luận
          <textarea data-dialog-initial-focus disabled={busyCommentIds.includes(editingComment.id)} value={editingCommentContent} onChange={(event) => setEditingCommentContent(event.target.value)} maxLength={5_000} rows={4} className="mt-1.5 w-full resize-y rounded-lg border border-border bg-surface-2 p-3 text-sm text-text outline-none focus:border-primary" />
        </label>
        <div className="mt-5 flex justify-end gap-2"><button type="button" disabled={busyCommentIds.includes(editingComment.id)} onClick={() => { setEditingComment(null); setEditingCommentContent('') }} className="rounded-lg border-0 bg-surface-2 px-4 py-2 text-sm font-semibold text-text hover:bg-surface-3">Hủy</button><button type="submit" disabled={!editingCommentContent.trim() || busyCommentIds.includes(editingComment.id)} aria-busy={busyCommentIds.includes(editingComment.id)} className="rounded-lg border-0 bg-primary px-4 py-2 text-sm font-semibold text-white disabled:cursor-not-allowed disabled:opacity-50">Lưu</button></div>
      </form>
    </AppDialog>}
    {isPostPendingDeletion && <AppDialog title="Xóa bài viết?" onClose={() => { if (!isDeleteAnimating && !pendingPostActionRef.current) setIsPostPendingDeletion(false) }}>
      <p className="mt-3 text-sm text-text-muted">Bài viết này sẽ bị xóa khỏi Fookbase.</p>
      <div className="mt-5 flex justify-end gap-2">
        <button data-dialog-initial-focus type="button" disabled={isDeleteAnimating || Boolean(pendingPostAction)} onClick={() => setIsPostPendingDeletion(false)} className="rounded-lg border-0 bg-surface-2 px-4 py-2 text-sm font-semibold text-text hover:bg-surface-3">Hủy</button>
        <AnimatedDeleteButton disabled={Boolean(pendingPostAction)} onBusyChange={setIsDeleteAnimating} onDelete={deletePost} onDeleted={() => { setIsPostPendingDeletion(false); syncSavedPost({ ...post, viewerHasSaved: false }); onPostDeleted?.(post.id) }} />
      </div>
    </AppDialog>}
    {commentPendingDeletion && <AppDialog title="Xóa bình luận?" onClose={() => { if (!isDeleteAnimating && !busyCommentIds.includes(commentPendingDeletion.id)) setCommentPendingDeletion(null) }}>
      <p className="mt-3 text-sm text-text-muted">Bình luận này sẽ bị xóa khỏi Fookbase.</p>
      <div className="mt-5 flex justify-end gap-2">
        <button data-dialog-initial-focus type="button" disabled={isDeleteAnimating || busyCommentIds.includes(commentPendingDeletion.id)} onClick={() => setCommentPendingDeletion(null)} className="rounded-lg border-0 bg-surface-2 px-4 py-2 text-sm font-semibold text-text hover:bg-surface-3">Hủy</button>
        <AnimatedDeleteButton disabled={busyCommentIds.includes(commentPendingDeletion.id)} onBusyChange={setIsDeleteAnimating} onDelete={deleteComment} onDeleted={() => setCommentPendingDeletion(null)} />
      </div>
    </AppDialog>}
    </>
  )
}
