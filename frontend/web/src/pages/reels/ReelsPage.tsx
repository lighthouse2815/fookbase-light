import { useCallback, useEffect, useLayoutEffect, useMemo, useRef, useState, type ReactNode, type RefObject } from 'react'
import { Link, useSearchParams } from 'react-router-dom'
import { ApiError } from '../../api/client'
import { mediaApi, type Media } from '../../api/media'
import { postsApi, type Comment, type CommentAuthor } from '../../api/posts'
import { reelsApi, type Reel, type ReelFeedMode } from '../../api/reels'
import { resolveProfileImageUrl, usersApi, type UserProfile } from '../../api/users'
import { useAuth } from '../../auth/useAuth'
import { usePreferences } from '../../preferences'
import AnimatedDeleteButton from '../../shared/components/AnimatedDeleteButton'
import AppDialog from '../../shared/components/AppDialog'
import TextWithReferences from '../../shared/components/TextWithReferences'
import { CommentComposer, DiscussionList } from '../feed/components/PostDiscussion'
import ShareDialog from '../feed/components/ShareDialog'
import { usePostInteractions } from '../feed/components/usePostInteractions'
import { Mascot } from 'page-mascot'
import './reels.css'

const supportedVideoTypes = new Set(['video/mp4', 'video/webm'])
const maximumVideoBytes = 500 * 1024 * 1024

function ReelsSidebar({ activeMode, onCreate, onSelectMode }: { activeMode: ReelFeedMode; onCreate: () => void; onSelectMode: (mode: ReelFeedMode) => void }) {
  return <aside className="absolute inset-y-0 left-0 z-20 hidden w-48 border-r border-white/10 bg-black px-3 py-2 lg:flex lg:flex-col">
    <div className="flex items-center gap-2 px-1 py-1">
      <Mascot
        directions="/mascots/tv-directions.webp"
        reactions="/mascots/tv-reactions.webp"
        size={44}
        label="Reels TV Mascot"
      />
      <h1 className="text-xl font-bold text-white">Reels</h1>
    </div>
    <nav className="mt-1 flex flex-col gap-1" aria-label="Điều hướng Reels">
      <button type="button" onClick={() => onSelectMode('forYou')} className={'flex h-9 items-center gap-3 rounded-md border-0 px-2.5 text-sm font-semibold cursor-pointer ' + (activeMode === 'forYou' ? 'bg-[#27292d] text-white' : 'bg-transparent text-white/70 hover:bg-white/10')}><span aria-hidden="true">★</span>Dành cho bạn</button>
      <button type="button" onClick={() => onSelectMode('following')} className={'flex h-9 items-center gap-3 rounded-md border-0 px-2.5 text-sm font-semibold cursor-pointer ' + (activeMode === 'following' ? 'bg-[#27292d] text-white' : 'bg-transparent text-white/70 hover:bg-white/10')}><span aria-hidden="true">▣</span>Đang theo dõi</button>
      <Link to="/profile" className="flex h-9 items-center gap-3 rounded-md px-2.5 text-sm font-semibold text-white/70 no-underline hover:bg-white/10"><span aria-hidden="true">◎</span>Trang cá nhân</Link>
    </nav>
    <button type="button" onClick={onCreate} className="mt-4 rounded-md border-0 bg-primary px-3 py-2 text-sm font-bold text-white cursor-pointer">＋ Tạo Reel</button>
  </aside>
}

function ReelAction({ label, count, active, onClick, children, buttonRef, expanded, controls }: { label: string; count?: number; active?: boolean; onClick: () => void; children: ReactNode; buttonRef?: RefObject<HTMLButtonElement | null>; expanded?: boolean; controls?: string }) {
  return <button ref={buttonRef} type="button" aria-label={label} aria-expanded={expanded} aria-controls={controls} onClick={onClick} className={'reel-action-btn flex min-w-11 flex-col items-center gap-0.5 border-0 bg-transparent px-0.5 text-xs font-semibold cursor-pointer max-md:drop-shadow-[0_1px_2px_rgba(0,0,0,0.85)] ' + (active ? 'text-primary-light' : 'text-white hover:text-white/70')}>
    <span className="reel-action-icon grid h-9 w-9 place-items-center rounded-full text-2xl leading-none max-md:bg-black/45 max-md:backdrop-blur-[2px]">{children}</span>
    {count !== undefined && <span className="whitespace-nowrap tabular-nums">{count.toLocaleString()}</span>}
  </button>
}

export default function ReelsPage() {
  const { session } = useAuth()
  const [searchParams] = useSearchParams()
  const requestedReelId = searchParams.get('reel')
  const [viewerProfile, setViewerProfile] = useState<UserProfile>()
  const [reels, setReels] = useState<Reel[]>([])
  const [activeIndex, setActiveIndex] = useState(0)
  const [nextCursor, setNextCursor] = useState<string | null>(null)
  const [feedMode, setFeedMode] = useState<ReelFeedMode>('forYou')
  const [isLoading, setIsLoading] = useState(true)
  const [isLoadingMore, setIsLoadingMore] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const [isCreateOpen, setIsCreateOpen] = useState(false)
  const [volume, setVolume] = useState(1)
  const [isMuted, setIsMuted] = useState(true)
  const listRef = useRef<HTMLDivElement>(null)
  const pendingPublishedReelId = useRef<string | null>(null)
  const firstReelId = reels[0]?.id
  const currentUserProfile = viewerProfile?.userId === session?.user.id ? viewerProfile : undefined

  useLayoutEffect(() => {
    if (!firstReelId || pendingPublishedReelId.current !== firstReelId) return
    pendingPublishedReelId.current = null
    listRef.current?.scrollTo({ top: 0, behavior: 'instant' })
  }, [firstReelId])

  useEffect(() => {
    if (!session?.user.id) return
    let isCurrent = true
    void usersApi.getCurrent()
      .then((profile) => {
        if (isCurrent) setViewerProfile(profile)
      })
      .catch(() => undefined)
    return () => { isCurrent = false }
  }, [session?.user.id])

  const load = useCallback(async (cursor?: string, append = false) => {
    if (append) setIsLoadingMore(true)
    else setIsLoading(true)
    setError(null)
    try {
      const page = requestedReelId && !cursor
        ? { items: [await reelsApi.get(requestedReelId)], nextCursor: null }
        : await reelsApi.getFeed(feedMode, cursor)
      setReels((current) => append
        ? [...current, ...page.items.filter((item) => !current.some((reel) => reel.id === item.id))]
        : page.items)
      setNextCursor(page.nextCursor)
    } catch (requestError) {
      setError(requestError instanceof ApiError ? requestError.message : 'Không thể tải Reels.')
    } finally {
      if (append) setIsLoadingMore(false)
      else setIsLoading(false)
    }
  }, [feedMode, requestedReelId])

  useEffect(() => {
    const timeoutId = window.setTimeout(() => { void load() }, 0)
    return () => window.clearTimeout(timeoutId)
  }, [load])

  const selectIndex = (index: number) => {
    const next = Math.max(0, Math.min(index, reels.length - 1))
    setActiveIndex(next)
    listRef.current?.querySelector<HTMLElement>(`[data-reel-index="${next}"]`)
      ?.scrollIntoView({ behavior: 'smooth', block: 'nearest' })
  }

  const updateReel = (updated: Reel) => {
    setReels((current) => current.map((reel) => reel.id === updated.id ? { ...reel, ...updated } : reel))
  }

  const showPublishedReel = (reel: Reel) => {
    pendingPublishedReelId.current = reel.id
    setReels((current) => [reel, ...current])
    setActiveIndex(0)
    setIsCreateOpen(false)
  }

  return (
    <div className="reel-page relative flex flex-col overflow-hidden bg-black">
      <ReelsSidebar activeMode={feedMode} onCreate={() => setIsCreateOpen(true)} onSelectMode={(mode) => { if (mode !== feedMode) { setActiveIndex(0); setFeedMode(mode) } }} />
      <nav aria-label="Chế độ Reels" className="z-20 grid shrink-0 grid-cols-[1fr_1fr_auto] gap-1 border-b border-white/10 bg-black p-2 lg:hidden">
        {([['forYou', 'Dành cho bạn'], ['following', 'Đang theo dõi']] as const).map(([mode, label]) => <button key={mode} type="button" aria-pressed={feedMode === mode} onClick={() => { if (mode !== feedMode) { setActiveIndex(0); setFeedMode(mode) } }} className={`min-w-0 truncate rounded-full px-2 py-2 text-xs font-semibold ${feedMode === mode ? 'bg-white/15 text-white' : 'text-white/70'}`}>{label}</button>)}
        <button type="button" onClick={() => setIsCreateOpen(true)} aria-label="Tạo Reel" className="whitespace-nowrap rounded-full bg-primary px-3 py-2 text-xs font-bold text-white">＋ Tạo</button>
      </nav>
      <div className="relative flex min-h-0 flex-1 flex-col">
      <div ref={listRef} className="reel-feed min-h-0 flex-1 snap-y snap-mandatory overflow-y-auto overflow-x-hidden overscroll-y-contain scroll-smooth md:px-16 lg:pl-48 lg:pr-16">
        {isLoading && <div className="grid h-full place-items-center text-sm text-text-muted">Đang tải Reels…</div>}
        {error && <div className="grid h-full place-items-center p-6"><div className="max-w-md rounded-xl border border-[#e41e3f]/40 bg-[#e41e3f]/10 p-4 text-sm text-[#ff8a9b]"><p>{error}</p><button type="button" onClick={() => void load()} className="mt-3 rounded-lg bg-primary px-3 py-2 text-white">Thử lại</button></div></div>}
        {!isLoading && !error && reels.length === 0 && (
          <div className="grid h-full place-items-center p-4 text-center">
            <div className="flex flex-col items-center gap-3">
              <Mascot
                directions="/mascots/tv-directions.webp"
                reactions="/mascots/tv-reactions.webp"
                size={88}
                label="TV Mascot"
              />
              <p className="text-lg font-semibold text-text">Chưa có Reel để xem</p>
              <button type="button" onClick={() => setIsCreateOpen(true)} className="mt-2 rounded-lg bg-primary px-4 py-2 text-sm font-semibold text-white">Tạo Reel đầu tiên</button>
            </div>
          </div>
        )}
        {reels.map((reel, index) => (
          <ReelCard
            key={reel.id}
            reel={reel}
            currentUserProfile={currentUserProfile}
            active={activeIndex === index}
            shouldLoadVideo={index === activeIndex || index === activeIndex + 1}
            volume={volume}
            isMuted={isMuted}
            onVolumeChange={(nextVolume) => { if (nextVolume > 0) setVolume(nextVolume); setIsMuted(nextVolume === 0) }}
            onToggleMute={() => setIsMuted((current) => !current)}
            index={index}
            onActivate={setActiveIndex}
            onUpdated={updateReel}
          />
        ))}
        {isLoadingMore && <div className="hidden py-4 text-center text-xs text-text-muted md:block">Đang tải thêm…</div>}
        {nextCursor && (
          <div className="flex snap-end justify-center bg-black py-3 pb-[max(0.75rem,env(safe-area-inset-bottom))] md:hidden">
            <button
              type="button"
              disabled={isLoadingMore}
              onClick={() => void load(nextCursor, true)}
              className="rounded-full bg-primary px-5 py-2 text-xs font-semibold text-white disabled:opacity-50"
            >
              {isLoadingMore ? 'Đang tải thêm…' : 'Tải thêm Reel'}
            </button>
          </div>
        )}
      </div>

      {reels.length > 0 && <div className="absolute right-2.5 top-1/2 z-30 hidden -translate-y-1/2 flex-col items-center gap-3 md:flex lg:right-3">
        <button type="button" disabled={activeIndex === 0} onClick={() => selectIndex(activeIndex - 1)} className="grid h-10 w-10 place-items-center rounded-full border-2 border-white bg-transparent text-white disabled:opacity-30 cursor-pointer" aria-label="Reel trước">
          <svg viewBox="0 0 24 24" className="h-5 w-5" fill="none" stroke="currentColor" strokeWidth="2.4" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true"><path d="m18 15-6-6-6 6" /></svg>
        </button>
        <button type="button" disabled={activeIndex >= reels.length - 1} onClick={() => selectIndex(activeIndex + 1)} className="grid h-10 w-10 place-items-center rounded-full border-2 border-white bg-transparent text-white disabled:opacity-30 cursor-pointer" aria-label="Reel tiếp theo">
          <svg viewBox="0 0 24 24" className="h-5 w-5" fill="none" stroke="currentColor" strokeWidth="2.4" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true"><path d="m6 9 6 6 6-6" /></svg>
        </button>
        {nextCursor && activeIndex >= reels.length - 1 && <button type="button" disabled={isLoadingMore} onClick={() => void load(nextCursor, true)} className="h-10 min-w-10 whitespace-nowrap rounded-full bg-primary px-1 text-[11px] font-semibold leading-none text-white disabled:opacity-50">Thêm</button>}
      </div>}
      </div>
      {isCreateOpen && <CreateReelDialog onClose={() => setIsCreateOpen(false)} onCreated={showPublishedReel} />}
    </div>
  )
}

function ReelCard({ reel, currentUserProfile, active, shouldLoadVideo, volume, isMuted, onVolumeChange, onToggleMute, index, onActivate, onUpdated }: {
  reel: Reel
  currentUserProfile?: UserProfile
  active: boolean
  shouldLoadVideo: boolean
  volume: number
  isMuted: boolean
  onVolumeChange: (volume: number) => void
  onToggleMute: () => void
  index: number
  onActivate: (index: number) => void
  onUpdated: (reel: Reel) => void
}) {
  const { session } = useAuth()
  const { t } = usePreferences()
  const currentUserId = session?.user.id ?? ''
  const post = useMemo(() => ({ ...reel, authorUserId: reel.author.userId, content: reel.caption, mediaIds: [reel.video.mediaId] }), [reel])
  const {
    discussion, comments, commentCount, commentsLoaded, commentsLoading: isLoadingComments,
    commentsLoadingMore, commentsError, commentsHasMore, commentSubmitting, busyCommentIds,
  } = usePostInteractions(post, currentUserId)
  const cardRef = useRef<HTMLElement>(null)
  const videoRef = useRef<HTMLVideoElement>(null)
  const commentButtonRef = useRef<HTMLButtonElement>(null)
  const draftVersionRef = useRef(0)
  const replyVersionRef = useRef(0)
  const [videoUrl, setVideoUrl] = useState<string | null>(null)
  const [posterUrl, setPosterUrl] = useState<string | null>(null)
  const visibleVideoUrl = shouldLoadVideo ? videoUrl : null
  const [isPaused, setIsPaused] = useState(false)
  const [isCommentsOpen, setIsCommentsOpen] = useState(false)
  const [commentText, setCommentText] = useState('')
  const [replyTarget, setReplyTarget] = useState<Comment | null>(null)
  const [editingComment, setEditingComment] = useState<Comment | null>(null)
  const [editingCommentContent, setEditingCommentContent] = useState('')
  const [commentPendingDeletion, setCommentPendingDeletion] = useState<Comment | null>(null)
  const [isDeleteAnimating, setIsDeleteAnimating] = useState(false)
  const [hasRecordedThreshold, setHasRecordedThreshold] = useState(false)
  const [hasRecordedCompletion, setHasRecordedCompletion] = useState(false)
  const [currentMs, setCurrentMs] = useState(0)
  const [isSaved, setIsSaved] = useState(reel.viewerHasSaved)
  const [isShareOpen, setIsShareOpen] = useState(false)
  const [isMoreOpen, setIsMoreOpen] = useState(false)
  const [isFollowingAuthor, setIsFollowingAuthor] = useState(reel.viewerFollowsAuthor)
  const commentsOpen = active && isCommentsOpen
  const commentsId = `reel-comments-${reel.id}`
  const commentAuthors = useMemo(() => {
    const authors: Record<string, CommentAuthor> = {}
    comments.forEach((comment) => { if (comment.author) authors[comment.author.userId] = comment.author })
    return authors
  }, [comments])
  const currentUserName = currentUserProfile?.displayName ?? commentAuthors[currentUserId]?.displayName ?? t('user')
  const composerProfile = currentUserProfile ?? commentAuthors[currentUserId]
  const replyTargetName = replyTarget ? commentAuthors[replyTarget.authorUserId]?.displayName ?? t('user') : undefined

  useEffect(() => {
    if (!commentsOpen) return
    const onKeyDown = (event: KeyboardEvent) => {
      if (event.key === 'Escape' && !event.defaultPrevented) {
        setIsCommentsOpen(false)
        commentButtonRef.current?.focus()
      }
    }
    window.addEventListener('keydown', onKeyDown)
    return () => window.removeEventListener('keydown', onKeyDown)
  }, [commentsOpen])

  useEffect(() => {
    const card = cardRef.current
    if (!card) return
    const observer = new IntersectionObserver((entries) => {
      if (entries.some((entry) => entry.isIntersecting && entry.intersectionRatio >= 0.7)) {
        onActivate(index)
      }
    }, { threshold: [0.7] })
    observer.observe(card)
    return () => observer.disconnect()
  }, [index, onActivate])

  useEffect(() => {
    if (!shouldLoadVideo || videoUrl) return
    const controller = new AbortController()
    void reelsApi.getVideoAccess(reel.id, controller.signal)
      .then((video) => { if (!controller.signal.aborted) setVideoUrl(video.url) })
      .catch(() => { if (!controller.signal.aborted) setIsPaused(true) })
    return () => controller.abort()
  }, [reel.id, shouldLoadVideo, videoUrl])

  useEffect(() => {
    if (!shouldLoadVideo || posterUrl) return
    const controller = new AbortController()
    void reelsApi.getPosterAccess(reel.id, controller.signal)
      .then((poster) => { if (!controller.signal.aborted) setPosterUrl(poster.url) })
      .catch(() => undefined)
    return () => controller.abort()
  }, [reel.id, shouldLoadVideo, posterUrl])

  useEffect(() => {
    if (videoRef.current) videoRef.current.volume = volume
  }, [volume, visibleVideoUrl])

  useEffect(() => {
    const video = videoRef.current
    if (!video) return
    let isCurrent = true
    if (active && !isPaused) {
      void video.play().catch(() => { if (isCurrent) setIsPaused(true) })
    } else {
      video.pause()
    }
    return () => {
      isCurrent = false
      if (video.isConnected) return
      video.pause()
      video.removeAttribute('src')
      video.load()
    }
  }, [active, isPaused, visibleVideoUrl])

  const toggleReaction = async () => {
    try {
      const updated = reel.viewerReaction
        ? await postsApi.removeReaction(reel.id)
        : await postsApi.setReaction(reel.id, 'like')
      onUpdated({ ...reel, ...updated, author: reel.author, caption: reel.caption, video: reel.video, viewCount: reel.viewCount, completionCount: reel.completionCount, reactionCount: Object.values(updated.reactionCounts).reduce((total, count) => total + count, 0) })
    } catch {
      // The persisted feed is authoritative; a later reload restores its current state.
    }
  }

  const openComments = () => {
    setIsCommentsOpen((current) => !current)
    if (!isCommentsOpen) void discussion.loadComments()
  }

  const saveReel = async () => {
    try {
      if (isSaved) await postsApi.removeSaved(reel.id)
      else await postsApi.save(reel.id)
      setIsSaved((current) => !current)
    } catch {
      // Saving can be retried from the same action without changing the Reel state.
    }
  }

  const followAuthor = async () => {
    if (isFollowingAuthor) return
    try {
      await usersApi.follow(reel.author.userId)
      setIsFollowingAuthor(true)
    } catch {
      // The follow action can be retried without interrupting playback.
    }
  }

  const chooseReplyTarget = (comment: Comment | null) => {
    replyVersionRef.current += 1
    setReplyTarget(comment)
  }

  const submitComment = async () => {
    if (!commentText.trim() || discussion.getSnapshot().commentSubmitting) return
    const draftVersion = draftVersionRef.current
    const replyVersion = replyVersionRef.current
    const created = await discussion.createComment(commentText, {
      userId: currentUserId, username: '',
      displayName: currentUserName, avatarUrl: composerProfile?.avatarUrl ?? null,
    }, replyTarget?.parentCommentId ?? replyTarget?.id)
    if (!created) return
    if (draftVersionRef.current === draftVersion) setCommentText('')
    if (replyVersionRef.current === replyVersion) chooseReplyTarget(null)
  }

  const saveCommentEdit = async () => {
    if (!editingComment || !editingCommentContent.trim()) return
    if (await discussion.updateComment(editingComment.id, editingCommentContent)) {
      setEditingComment(null)
      setEditingCommentContent('')
    }
  }

  const deleteComment = async () => {
    if (!commentPendingDeletion) return false
    const removed = await discussion.deleteComment(commentPendingDeletion.id)
    if (removed && (replyTarget?.id === commentPendingDeletion.id || replyTarget?.parentCommentId === commentPendingDeletion.id)) chooseReplyTarget(null)
    return removed
  }

  const recordThreshold = (completed: boolean) => {
    const video = videoRef.current
    if (!video) return
    const duration = Math.min(Math.floor(video.currentTime * 1000), reel.video.durationMs)
    if (duration <= 0) return
    if (completed && hasRecordedCompletion) {
      void reelsApi.recordView(reel.id, reel.video.durationMs, true, true)
      return
    }
    if (!completed && hasRecordedThreshold) return
    if (completed) setHasRecordedCompletion(true)
    else setHasRecordedThreshold(true)
    void reelsApi.recordView(reel.id, completed ? reel.video.durationMs : duration, completed, false)
  }

  const initial = reel.author.displayName.slice(0, 2).toUpperCase()
  const volumePercent = isMuted ? 0 : Math.round(volume * 100)
  return (
    <section ref={cardRef} data-reel-index={index} className="relative flex h-full snap-start items-center justify-center overflow-hidden bg-black p-0 md:px-2 md:py-2 lg:px-4" onMouseEnter={() => onActivate(index)}>
      <div className={`reel-stage ${commentsOpen ? 'reel-stage--comments-open' : ''}`}>
      <div className="reel-viewer">
      <div className="reel-player-frame">
      <div className="reel-player relative z-0 overflow-hidden rounded-lg bg-surface shadow-2xl">
        {visibleVideoUrl ? (
          <video
            ref={videoRef}
            src={visibleVideoUrl}
            poster={posterUrl ?? undefined}
            preload={active ? 'auto' : 'metadata'}
            muted={isMuted || !active}
            playsInline
            className="h-full w-full object-contain"
            onLoadedMetadata={(event) => { if (currentMs > 0) event.currentTarget.currentTime = currentMs / 1000 }}
            onPlay={() => { onActivate(index); setIsPaused(false) }}
            onTimeUpdate={(event) => {
              const milliseconds = Math.floor(event.currentTarget.currentTime * 1000)
              setCurrentMs(milliseconds)
              const threshold = Math.min(3_000, reel.video.durationMs * 0.25)
              if (milliseconds >= threshold) recordThreshold(false)
            }}
            onEnded={() => { setIsPaused(true); recordThreshold(true) }}
          />
        ) : posterUrl ? (
          <img src={posterUrl} alt="" loading="lazy" decoding="async" className="h-full w-full object-contain" />
        ) : <div className="grid h-full place-items-center text-sm text-text-muted">Đang chuẩn bị video…</div>}
        <button type="button" onClick={() => { const video = videoRef.current; if (!video) return; if (video.paused) { if (video.ended) video.currentTime = 0; void video.play(); setIsPaused(false) } else { video.pause(); setIsPaused(true) } }} className="absolute inset-0 border-0 bg-transparent" aria-label={isPaused ? 'Phát Reel' : 'Tạm dừng Reel'} />
        <div role="group" aria-label="Điều chỉnh âm thanh Reel" className="reel-audio absolute left-3 right-3 top-3 z-10 flex w-fit max-w-[calc(100%-1.5rem)] items-center gap-2 rounded-full bg-black/45 pr-3 text-white">
          <button type="button" onClick={onToggleMute} className="reel-audio-mute grid h-10 w-10 shrink-0 place-items-center rounded-full border-0 bg-transparent text-lg cursor-pointer focus-visible:outline-2 focus-visible:outline-white" aria-label={isMuted ? 'Bật âm thanh' : 'Tắt âm thanh'} aria-pressed={isMuted}>{isMuted ? '🔇' : '🔊'}</button>
          <input aria-label="Âm lượng Reel" aria-valuetext={`${volumePercent}%`} type="range" min="0" max="100" step="1" value={volumePercent} onChange={(event) => onVolumeChange(Number(event.target.value) / 100)} className="reel-audio-range h-10 w-20 min-w-0 accent-white cursor-pointer focus-visible:outline-2 focus-visible:outline-white sm:w-24" />
          <span aria-hidden="true" className="w-8 shrink-0 text-right text-xs tabular-nums">{volumePercent}%</span>
        </div>
        <div className="reel-overlay-bottom absolute inset-x-0 bottom-0 z-10 bg-linear-to-t from-black/95 via-black/55 to-transparent px-4 pb-3 pt-24 text-white pointer-events-none max-md:px-3 max-md:pb-[max(0.625rem,env(safe-area-inset-bottom))] max-md:pt-14">
          <div className="reel-overlay-bottom-meta max-md:mr-20">
          <div className="flex items-center gap-2">
            <Link to={`/profile/${reel.author.userId}`} className="group pointer-events-auto inline-flex min-w-0 items-center gap-2 rounded-md text-white no-underline focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-white">
              <span aria-hidden="true" className="reel-author-avatar grid h-10 w-10 shrink-0 place-items-center overflow-hidden rounded-full bg-primary text-xs font-bold">
                {reel.author.avatarUrl ? <img src={resolveProfileImageUrl(reel.author.avatarUrl)} alt="" loading="lazy" decoding="async" className="h-full w-full object-cover" /> : initial}
              </span>
              <span className="min-w-0 truncate text-sm font-semibold group-hover:underline">{reel.author.displayName}</span>
            </Link>
            {currentUserId !== reel.author.userId && (
              <button type="button" onClick={() => void followAuthor()} disabled={isFollowingAuthor} className="pointer-events-auto shrink-0 rounded border border-white/60 bg-transparent px-2 py-1 text-xs font-semibold text-white cursor-pointer hover:bg-white/15 disabled:cursor-default disabled:opacity-70">
                {t(isFollowingAuthor ? 'following' : 'follow')}
              </button>
            )}
          </div>
          {reel.caption && <TextWithReferences content={reel.caption} mentions={reel.mentions} className="reel-caption pointer-events-auto mt-2 block whitespace-pre-wrap break-words text-sm leading-5" />}
          <p className="reel-views mt-1 text-xs text-white/70">{reel.viewCount.toLocaleString()} lượt xem</p>
          </div>
          <input aria-label="Tiến trình Reel" type="range" min="0" max={reel.video.durationMs} value={Math.min(currentMs, reel.video.durationMs)} onChange={(event) => { const next = Number(event.target.value); if (videoRef.current) videoRef.current.currentTime = next / 1000; setCurrentMs(next) }} className="reel-progress mt-3 w-full accent-primary pointer-events-auto max-md:mt-2" />
        </div>
      </div>
      <div className="reel-actions z-10 flex flex-col items-center gap-3">
        <ReelAction label="Thích Reel" count={reel.reactionCount} active={Boolean(reel.viewerReaction)} onClick={() => void toggleReaction()}>♡</ReelAction>
        <ReelAction label="Xem bình luận" count={commentCount} active={commentsOpen} expanded={commentsOpen} controls={commentsId} buttonRef={commentButtonRef} onClick={openComments}><svg viewBox="0 0 24 24" className="h-6 w-6" fill="none" stroke="currentColor" strokeWidth="1.8" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true"><path d="M21 11.5a8.5 8.5 0 0 1-8.5 8.5H4l-2 2V11.5a8.5 8.5 0 0 1 8.5-8.5h2a8.5 8.5 0 0 1 8.5 8.5Z" /><path d="M7 9h10M7 13h7" /></svg></ReelAction>
        <ReelAction label="Chia sẻ Reel" onClick={() => setIsShareOpen(true)}>↗</ReelAction>
        <div className="relative"><ReelAction label="Tùy chọn khác" onClick={() => setIsMoreOpen((current) => !current)}><span className="text-lg leading-none">•••</span></ReelAction>{isMoreOpen && <button type="button" onClick={() => void saveReel()} className="reel-more-menu absolute bottom-0 right-12 whitespace-nowrap rounded-md border-0 bg-surface px-3 py-2 text-xs font-bold text-text shadow-lg cursor-pointer">{isSaved ? 'Bỏ lưu Reel' : 'Lưu Reel'}</button>}</div>
      </div>
      </div>
      </div>
      {commentsOpen && <button type="button" className="reel-comments-backdrop" aria-label={t('closeComments')} onClick={() => setIsCommentsOpen(false)} />}
      <div className="reel-comments-shell" aria-hidden={!commentsOpen} inert={!commentsOpen}>
        <aside id={commentsId} aria-labelledby={`${commentsId}-title`} className="reel-comments flex flex-col overflow-hidden rounded-t-2xl border border-x-0 border-b-0 border-border bg-surface text-text shadow-2xl md:rounded-xl md:border">
          <header className="reel-comments-header flex shrink-0 items-center justify-between border-b border-border px-4 py-3">
            <div className="flex items-center gap-2"><h2 id={`${commentsId}-title`} className="text-lg font-bold">{t('reelComments')}</h2><span className="text-sm text-text-muted">{commentCount.toLocaleString()}</span></div>
            <button type="button" onClick={() => { setIsCommentsOpen(false); commentButtonRef.current?.focus() }} aria-label={t('closeComments')} className="grid h-9 w-9 place-items-center rounded-full text-2xl text-text-muted transition-colors hover:bg-surface-2 hover:text-text focus-visible:outline-2 focus-visible:outline-primary">×</button>
          </header>
          <div className="min-h-0 flex-1 space-y-5 overflow-y-auto overscroll-contain px-4 py-4" aria-busy={isLoadingComments}>
            <DiscussionList
              comments={comments} commentAuthors={commentAuthors} currentUserId={currentUserId}
              isLoading={isLoadingComments} isLoadingMore={commentsLoadingMore}
              error={!commentsLoaded ? commentsError : null} paginationError={commentsLoaded ? commentsError : null}
              hasMore={commentsHasMore} loadingLabel={t('loading')} loadMoreLabel={t('loadMoreComments')}
              editLabel={t('edit')} deleteLabel={t('delete')}
              onLoadMore={() => void discussion.loadComments(true)} onRetryLoad={() => void discussion.loadComments()}
              onReply={chooseReplyTarget} onEdit={(comment) => { setEditingComment(comment); setEditingCommentContent(comment.content) }}
              onDelete={setCommentPendingDeletion}
              onReact={(comment, type) => void discussion.reactToComment(comment.id, type)}
              onRemoveReaction={(comment) => void discussion.reactToComment(comment.id)}
              reactingCommentId={null} busyCommentIds={busyCommentIds}
            />
          </div>
          <CommentComposer currentUserProfile={composerProfile} currentUserName={currentUserName} value={commentText} placeholder={replyTargetName ? `Trả lời ${replyTargetName}` : t('writeComment')} sendLabel={t('send')} isSubmitting={commentSubmitting} replyingToName={replyTargetName} onCancelReply={() => chooseReplyTarget(null)} onChange={(event) => { draftVersionRef.current += 1; setCommentText(event.target.value) }} onSubmit={(event) => { event.preventDefault(); void submitComment() }} />
        </aside>
      </div>
      </div>
      {isShareOpen && <ShareDialog postId={reel.id} onClose={() => setIsShareOpen(false)} />}
      {editingComment && <AppDialog title="Chỉnh sửa bình luận" onClose={() => { if (!busyCommentIds.includes(editingComment.id)) setEditingComment(null) }}>
        <form onSubmit={(event) => { event.preventDefault(); void saveCommentEdit() }}>
          <label className="mt-4 block text-sm font-semibold text-text">Nội dung bình luận
            <textarea data-dialog-initial-focus disabled={busyCommentIds.includes(editingComment.id)} value={editingCommentContent} onChange={(event) => setEditingCommentContent(event.target.value)} maxLength={5_000} rows={4} className="mt-1.5 w-full resize-y rounded-lg border border-border bg-surface-2 p-3 text-sm text-text outline-none focus:border-primary" />
          </label>
          <div className="mt-5 flex justify-end gap-2"><button type="button" disabled={busyCommentIds.includes(editingComment.id)} onClick={() => setEditingComment(null)} className="rounded-lg border-0 bg-surface-2 px-4 py-2 text-sm font-semibold text-text hover:bg-surface-3">Hủy</button><button type="submit" disabled={!editingCommentContent.trim() || busyCommentIds.includes(editingComment.id)} aria-busy={busyCommentIds.includes(editingComment.id)} className="rounded-lg border-0 bg-primary px-4 py-2 text-sm font-semibold text-white disabled:opacity-50">Lưu</button></div>
        </form>
      </AppDialog>}
      {commentPendingDeletion && <AppDialog title="Xóa bình luận?" onClose={() => { if (!isDeleteAnimating && !busyCommentIds.includes(commentPendingDeletion.id)) setCommentPendingDeletion(null) }}>
        <p className="mt-3 text-sm text-text-muted">Bình luận này sẽ bị xóa khỏi Fookbase.</p>
        <div className="mt-5 flex justify-end gap-2">
          <button data-dialog-initial-focus type="button" disabled={isDeleteAnimating || busyCommentIds.includes(commentPendingDeletion.id)} onClick={() => setCommentPendingDeletion(null)} className="rounded-lg border-0 bg-surface-2 px-4 py-2 text-sm font-semibold text-text hover:bg-surface-3">Hủy</button>
          <AnimatedDeleteButton disabled={busyCommentIds.includes(commentPendingDeletion.id)} onBusyChange={setIsDeleteAnimating} onDelete={deleteComment} onDeleted={() => setCommentPendingDeletion(null)} />
        </div>
      </AppDialog>}
    </section>
  )
}

function CreateReelDialog({ onClose, onCreated }: { onClose: () => void; onCreated: (reel: Reel) => void }) {
  const inputRef = useRef<HTMLInputElement>(null)
  const publicationRef = useRef<AbortController | null>(null)
  const [media, setMedia] = useState<Media | null>(null)
  const [caption, setCaption] = useState('')
  const [privacy, setPrivacy] = useState<'public' | 'friends' | 'onlyMe'>('public')
  const [progress, setProgress] = useState(0)
  const [previewUrl, setPreviewUrl] = useState<string | null>(null)
  const [posterUrl, setPosterUrl] = useState<string | null>(null)
  const [error, setError] = useState<string | null>(null)
  const [isUploading, setIsUploading] = useState(false)
  const [isPublishing, setIsPublishing] = useState(false)

  useEffect(() => {
    return () => publicationRef.current?.abort()
  }, [])

  useEffect(() => {
    if (media?.status !== 'Processing' || isPublishing) return
    let disposed = false
    const intervalId = window.setInterval(() => {
      void mediaApi.getMetadata(media.id)
        .then((nextMedia) => { if (!disposed) { setMedia(nextMedia); setError(null) } })
        .catch(() => { if (!disposed) setError('Không thể kiểm tra trạng thái xử lý video.') })
    }, 2_000)
    return () => { disposed = true; window.clearInterval(intervalId) }
  }, [media?.id, media?.status, isPublishing])

  useEffect(() => {
    if (media?.status !== 'Ready' || !media.hasProcessedVideo) return
    let disposed = false
    Promise.all([mediaApi.getReadUrl(media.id), mediaApi.getPosterReadUrl(media.id)])
      .then(([video, poster]) => { if (!disposed) { setPreviewUrl(video.url); setPosterUrl(poster.url) } })
      .catch(() => { if (!disposed) setError('Không thể tạo bản xem trước riêng tư.') })
    return () => { disposed = true }
  }, [media?.hasProcessedVideo, media?.id, media?.status])

  const chooseFile = async (file: File | undefined) => {
    if (!file) return
    if (!supportedVideoTypes.has(file.type) || file.size <= 0 || file.size > maximumVideoBytes) {
      setError('Chỉ hỗ trợ MP4/WebM tối đa 500 MB.')
      return
    }
    setError(null)
    setMedia(null)
    setPreviewUrl(null)
    setPosterUrl(null)
    setIsUploading(true)
    try {
      setMedia(await mediaApi.uploadFileWithMetadata(file, setProgress))
    } catch (requestError) {
      setError(requestError instanceof Error ? requestError.message : 'Không thể tải video lên.')
    } finally {
      setIsUploading(false)
    }
  }

  const publish = async () => {
    if (!media || isUploading || isPublishing ||
      (media.status !== 'Processing' && (media.status !== 'Ready' || !media.hasProcessedVideo))) return
    const publication = new AbortController()
    publicationRef.current = publication
    setIsPublishing(true)
    setError(null)
    try {
      let readyMedia = media
      while (readyMedia.status === 'Processing') {
        await new Promise((resolve) => window.setTimeout(resolve, 2_000))
        if (publication.signal.aborted) return
        readyMedia = await mediaApi.getMetadata(media.id)
        if (publication.signal.aborted) return
        setMedia(readyMedia)
      }
      if (readyMedia.status !== 'Ready' || !readyMedia.hasProcessedVideo) {
        throw new Error('Xử lý video thất bại. Hãy chọn video khác.')
      }
      onCreated(await reelsApi.create({ caption: caption.trim(), privacy, videoMediaId: readyMedia.id }))
    } catch (requestError) {
      if (!publication.signal.aborted) {
        setError(requestError instanceof Error ? requestError.message : 'Không thể xuất bản Reel.')
      }
    } finally {
      if (publicationRef.current === publication) publicationRef.current = null
      if (!publication.signal.aborted) setIsPublishing(false)
    }
  }

  const isProcessing = media?.status === 'Processing'
  const canPublish = isProcessing || (media?.status === 'Ready' && media.hasProcessedVideo)
  const status = isUploading ? `Đang tải lên ${progress}%` : isProcessing ? (isPublishing ? 'Đang xử lý video. Reel sẽ được đăng khi video sẵn sàng. Giữ cửa sổ này mở; đóng để hủy đăng.' : 'Đang xử lý video… Có thể mất vài phút. Bạn có thể bấm Xuất bản Reel ngay, không cần tải lại video.') : media?.status === 'Failed' ? 'Xử lý video thất bại. Hãy chọn video khác.' : media?.status === 'Ready' ? 'Video đã sẵn sàng để xuất bản.' : 'Chọn một video MP4 hoặc WebM.'
  return <div className="fixed inset-0 z-[70] grid place-items-center bg-black/75 p-3"><div role="dialog" aria-modal="true" aria-label="Tạo Reel" className="max-h-[calc(100dvh-1.5rem)] w-full max-w-xl overflow-y-auto rounded-2xl border border-border bg-surface p-5 shadow-2xl"><div className="flex items-center justify-between"><h1 className="text-lg font-bold text-text">Tạo Reel</h1><button type="button" onClick={onClose} aria-label="Đóng" disabled={isUploading || (isPublishing && !isProcessing)} className="border-0 bg-transparent text-lg text-text-muted">✕</button></div><div className="mt-4 rounded-xl border border-dashed border-border bg-surface-2 p-4 text-center"><input ref={inputRef} type="file" accept="video/mp4,video/webm" className="hidden" onChange={(event) => { void chooseFile(event.target.files?.[0]); event.target.value = '' }} /><button type="button" onClick={() => inputRef.current?.click()} disabled={isUploading || isPublishing} className="rounded-lg bg-primary px-4 py-2 text-sm font-semibold text-white">Chọn video</button><p className="mt-3 text-sm text-text-muted" role="status">{status}</p>{previewUrl && <video src={previewUrl} poster={posterUrl ?? undefined} controls className="mt-3 max-h-64 w-full rounded-lg bg-black" />}</div><textarea value={caption} maxLength={10_000} disabled={isPublishing} onChange={(event) => setCaption(event.target.value)} placeholder="Thêm chú thích (không bắt buộc)" className="mt-4 min-h-24 w-full rounded-lg border border-border bg-surface-2 p-3 text-sm text-text outline-none" /><select value={privacy} disabled={isPublishing} onChange={(event) => setPrivacy(event.target.value as typeof privacy)} className="mt-3 rounded-lg border border-border bg-surface-2 px-3 py-2 text-sm text-text"><option value="public">Công khai</option><option value="friends">Bạn bè</option><option value="onlyMe">Chỉ mình tôi</option></select>{error && <p className="mt-3 text-sm text-[#ff8a9b]">{error}</p>}<button type="button" onClick={() => void publish()} disabled={!canPublish || isUploading || isPublishing} className="mt-4 w-full rounded-lg bg-primary py-2.5 text-sm font-semibold text-white disabled:cursor-not-allowed disabled:opacity-40">{isPublishing ? (isProcessing ? 'Đang chờ video…' : 'Đang xuất bản…') : 'Xuất bản Reel'}</button></div></div>
}
