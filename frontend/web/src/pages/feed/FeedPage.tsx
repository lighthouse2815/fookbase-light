import { useCallback, useEffect, useLayoutEffect, useRef, useState } from 'react'
import { Link } from 'react-router-dom'
import { ApiError } from '../../api/client'
import { feedApi } from '../../api/feed'
import type { FeedItem, FeedMode } from '../../api/feed'
import { mediaApi } from '../../api/media'
import { postsApi } from '../../api/posts'
import type { Post } from '../../api/posts'
import { birthdaysApi } from '../../api/users'
import { useAuth } from '../../auth/useAuth'
import { usePreferences } from '../../preferences'
import { Mascot } from 'page-mascot'
import PaginationControls from '../../shared/components/PaginationControls'
import FeedReelCard from './components/FeedReelCard'
import FeedShareCard from './components/FeedShareCard'
import LivePostCard from './components/LivePostCard'
import NewPostBox from './components/NewPostBox'
import SidebarAd from './components/SidebarAd'
import StoryTray from './components/StoryTray'
import { clearFeedSnapshot, readFeedSnapshot, saveFeedSnapshot } from './feedSnapshot'
import { authSessionChangedEvent, getAuthSession } from '../../auth/session'

export default function FeedPage() {
  const { session } = useAuth()
  return <FeedContent key={session!.user.id} userId={session!.user.id} />
}

function FeedContent({ userId }: { userId: string }) {
  const { session } = useAuth()
  const { t } = usePreferences()
  const [initial] = useState(() => readFeedSnapshot(userId))
  const [mode, setMode] = useState<FeedMode>(initial?.mode ?? 'home')
  const [posts, setPosts] = useState<FeedItem[]>(initial?.posts ?? [])
  const [isLoading, setIsLoading] = useState(!initial)
  const [isLoadingMore, setIsLoadingMore] = useState(false)
  const [nextCursor, setNextCursor] = useState<string | null>(initial?.nextCursor ?? null)
  const [error, setError] = useState<string | null>(null)
  const [loadMoreError, setLoadMoreError] = useState<string | null>(null)
  const [todayBirthdayCount, setTodayBirthdayCount] = useState(0)
  const feedEndRef = useRef<HTMLDivElement | null>(null)
  const newlyPostedRef = useRef(new Set<string>())
  const requestRef = useRef<AbortController | null>(null)
  const snapshotRef = useRef<{ asOfUtc: string; nextCursor: string | null; mode: FeedMode } | null>(initial)
  const currentModeRef = useRef(mode)
  const mountedRef = useRef(false)
  const cachedModeRef = useRef(initial?.mode)
  const scrollRef = useRef(initial?.scrollY ?? 0)
  const latestFeedRef = useRef({ mode, posts, nextCursor })
  useLayoutEffect(() => { latestFeedRef.current = { mode, posts, nextCursor } }, [mode, posts, nextCursor])

  useLayoutEffect(() => {
    if (!initial) return
    window.scrollTo(0, initial.scrollY)
    const frame = window.requestAnimationFrame(() => window.scrollTo(0, initial.scrollY))
    return () => window.cancelAnimationFrame(frame)
  }, [initial])

  useEffect(() => {
    const persist = () => {
      const current = latestFeedRef.current
      const page = snapshotRef.current
      if (page && page.mode === current.mode && getAuthSession()?.user.id === userId) {
        saveFeedSnapshot(userId, { ...current, asOfUtc: page.asOfUtc, scrollY: scrollRef.current, savedAt: Date.now() })
      }
    }
    const scrolled = () => { scrollRef.current = window.scrollY; persist() }
    const sessionChanged = () => { if (getAuthSession()?.user.id !== userId) clearFeedSnapshot() }
    window.addEventListener('scroll', scrolled, { passive: true })
    window.addEventListener(authSessionChangedEvent, sessionChanged)
    return () => {
      persist()
      window.removeEventListener('scroll', scrolled)
      window.removeEventListener(authSessionChangedEvent, sessionChanged)
    }
  }, [userId])

  const loadFeed = useCallback(async (cursor?: string) => {
    const append = cursor !== undefined
    const snapshot = snapshotRef.current
    if (append && (requestRef.current || !snapshot || snapshot.mode !== mode || snapshot.nextCursor !== cursor)) return

    requestRef.current?.abort()
    const controller = new AbortController()
    requestRef.current = controller
    if (append) {
      setIsLoadingMore(true)
      setLoadMoreError(null)
    } else {
      setIsLoading(true)
      setIsLoadingMore(false)
      setError(null)
      setLoadMoreError(null)
    }

    try {
      const request = mode === 'following' ? feedApi.getFollowing : feedApi.getHome
      const page = await request(cursor, 20, { signal: controller.signal })
      if (controller.signal.aborted || requestRef.current !== controller) return
      if (append && snapshot?.asOfUtc !== page.asOfUtc) {
        throw new ApiError(t('feedChangedRefresh'), 409)
      }
      snapshotRef.current = { asOfUtc: page.asOfUtc, nextCursor: page.nextCursor, mode }
      setPosts((currentPosts) => {
        if (!append) {
          const recentIds = newlyPostedRef.current
          const recent = currentPosts.filter((item) => recentIds.has(item.id))
          return [...recent, ...page.items.filter((item) => !recentIds.has(item.id))]
        }
        const existingIds = new Set(currentPosts.map((item) => item.id))
        return [...currentPosts, ...page.items.filter((item) => !existingIds.has(item.id))]
      })
      setNextCursor(page.nextCursor)
    } catch (requestError) {
      if (controller.signal.aborted || requestRef.current !== controller) return
      if (append && requestError instanceof ApiError && (requestError.status === 400 || requestError.status === 409)) {
        snapshotRef.current = null
        clearFeedSnapshot()
        setNextCursor(null)
        setLoadMoreError(t('feedChangedRefresh'))
        return
      }
      const message = requestError instanceof ApiError ? requestError.message : t('unableLoadFeed')
      if (append) setLoadMoreError(message)
      else setError(message)
    } finally {
      if (requestRef.current === controller) {
        requestRef.current = null
        if (append) setIsLoadingMore(false)
        else setIsLoading(false)
      }
    }
  }, [mode, t])

  useEffect(() => {
    mountedRef.current = true
    const timeoutId = window.setTimeout(() => {
      if (cachedModeRef.current === mode) { cachedModeRef.current = undefined; return }
      void loadFeed()
    }, 0)

    return () => {
      mountedRef.current = false
      window.clearTimeout(timeoutId)
      requestRef.current?.abort()
      requestRef.current = null
    }
  }, [loadFeed, mode])

  const autoLoadCursor = isLoading || isLoadingMore || error || loadMoreError ? null : nextCursor

  useEffect(() => {
    const feedEnd = feedEndRef.current
    if (!feedEnd || autoLoadCursor === null) return

    const observer = new IntersectionObserver((entries) => {
      if (entries.at(-1)?.isIntersecting) void loadFeed(autoLoadCursor)
    }, { rootMargin: '0px 0px 600px 0px' })
    observer.observe(feedEnd)

    return () => {
      observer.disconnect()
      observer.takeRecords()
    }
  }, [autoLoadCursor, loadFeed])

  useEffect(() => { void birthdaysApi.getToday().then((items) => setTodayBirthdayCount(items.length)).catch(() => undefined) }, [])

  const chooseMode = (nextMode: FeedMode) => {
    if (nextMode === mode) return
    requestRef.current?.abort()
    requestRef.current = null
    snapshotRef.current = null
    currentModeRef.current = nextMode
    newlyPostedRef.current.clear()
    setPosts([])
    setNextCursor(null)
    setError(null)
    setLoadMoreError(null)
    setIsLoading(true)
    setIsLoadingMore(false)
    scrollRef.current = 0
    setMode(nextMode)
  }

  const handleNewPost = async (
    content: string,
    files: readonly File[],
    onUploadProgress: (progress: number) => void,
    privacy: 'public' | 'friends' | 'onlyMe',
    textBackground: string | null,
  ) => {
    const mediaIds = await mediaApi.uploadFiles(files, onUploadProgress)
    const post = await postsApi.create({ content, privacy, mediaIds, textBackground })
    if (!mountedRef.current || currentModeRef.current !== mode || !session) return

    const identity = post.displayAuthor ?? {
      type: 'user' as const, id: userId, username: session.user.username, name: session.user.username, avatarUrl: null,
    }
    const item: FeedItem = {
      ...post,
      contentType: 'standardPost',
      containerType: 'profile',
      container: { id: userId, name: identity.name },
      displayAuthor: identity,
      author: { userId, username: identity.username, displayName: identity.name, avatarUrl: identity.avatarUrl },
      media: [],
      video: null,
      reactionCount: 0,
      isSuggested: false,
    }
    newlyPostedRef.current.add(item.id)
    setPosts((current) => [item, ...current.filter((entry) => entry.id !== item.id)])
  }

  const mergeUpdatedPost = (updatedPost: Post) => {
    const merge = (post: FeedItem): FeedItem => ({
      ...post,
      content: updatedPost.content,
      privacy: updatedPost.privacy,
      updatedAtUtc: updatedPost.updatedAtUtc,
      mediaIds: updatedPost.mediaIds,
      commentCount: updatedPost.commentCount,
      reactionCounts: updatedPost.reactionCounts,
      viewerReaction: updatedPost.viewerReaction,
      textBackground: updatedPost.textBackground,
      mentions: updatedPost.mentions,
      reactionCount: Object.values(updatedPost.reactionCounts).reduce((total, count) => total + count, 0),
    })
    setPosts((currentPosts) => currentPosts.map((post) => {
      if (post.id === updatedPost.id) return merge(post)
      if (post.share?.originalPost.id === updatedPost.id) {
        return { ...post, share: { ...post.share, originalPost: updatedPost } }
      }
      return post
    }))
  }

  return (
    <div className="grid min-h-screen grid-cols-1 px-2 py-4 sm:px-4 max-xl:has-[>aside]:grid-rows-[auto_1fr] xl:grid-cols-[minmax(0,1fr)_minmax(0,680px)_minmax(0,1fr)] xl:has-[>aside]:grid-cols-[minmax(280px,1fr)_minmax(0,680px)_minmax(320px,1fr)] xl:has-[>aside]:gap-x-4">
      <SidebarAd />
      <div className="flex w-full min-w-0 max-w-[680px] flex-col gap-4 justify-self-center xl:col-start-2 xl:row-start-1">
        <div className="flex items-center gap-3 rounded-2xl border border-border bg-surface px-4 py-2.5 shadow-sm">
          <Mascot
            directions="/mascots/fox-directions.webp"
            reactions="/mascots/fox-reactions.webp"
            size={56}
            label="Feed Fooky Mascot"
          />
          <div className="min-w-0 flex-1">
            <p className="text-sm font-bold text-text">Bảng tin Fookbase</p>
            <p className="text-xs text-text-muted">Fooky chào bạn! Hôm nay bạn có tin gì mới không?</p>
          </div>
        </div>
        <NewPostBox onPost={handleNewPost} />
        <StoryTray />
        {todayBirthdayCount > 0 && <Link to="/birthdays" className="rounded-xl border border-border bg-surface px-4 py-3 text-sm font-medium text-text no-underline">🎂 {todayBirthdayCount} bạn có sinh nhật hôm nay</Link>}
        <section className="rounded-xl border border-border bg-surface p-3">
          <div className="flex flex-wrap items-center justify-between gap-2">
            <nav aria-label={t('feedModes')} className="flex gap-2">
              {(['home', 'following'] as const).map((value) => <button key={value} type="button" aria-pressed={mode === value} onClick={() => chooseMode(value)} className={`rounded-full border-none px-4 py-2 text-sm font-semibold cursor-pointer ${mode === value ? 'bg-primary text-white' : 'bg-surface-2 text-text-muted hover:text-text'}`}>{t(value)}</button>)}
            </nav>
            <button type="button" onClick={() => void loadFeed()} disabled={isLoading} className="rounded-lg border border-border bg-transparent px-3 py-2 text-xs font-semibold text-text cursor-pointer disabled:opacity-50">{t('refresh')}</button>
          </div>
          <p className="mt-2 px-1 text-xs leading-relaxed text-text-muted">{t(mode === 'home' ? 'homeFeedDescription' : 'followingFeedDescription')}</p>
        </section>
        <div className="flex flex-col gap-4" aria-busy={isLoading || isLoadingMore}>
          {error && <div role="alert" className="rounded-lg bg-[#e41e3f]/10 border border-[#e41e3f]/40 p-3 text-sm text-[#ff8a9b]"><p>{error}</p><button type="button" onClick={() => void loadFeed()} className="mt-2 rounded-md border border-[#ff8a9b]/50 bg-transparent px-3 py-1 text-xs font-semibold text-[#ff8a9b] cursor-pointer">{t('refresh')}</button></div>}
          {isLoading && posts.length > 0 && <p role="status" className="text-sm text-text-muted">{t('feedRefreshing')}</p>}
          {isLoading && posts.length === 0 && <div className="flex flex-col gap-4" aria-label={t('loadingFeed')}><div className="h-52 rounded-xl bg-surface-2 animate-pulse" /><div className="h-52 rounded-xl bg-surface-2 animate-pulse" /></div>}
          {!isLoading && posts.length === 0 && nextCursor === null && !error && !loadMoreError && (
            <div className="flex flex-col items-center gap-3 rounded-xl border border-border bg-surface py-10 px-4 text-center">
              <Mascot
                directions="/mascots/fox-directions.webp"
                reactions="/mascots/fox-reactions.webp"
                size={96}
                label="Feed mascot"
              />
              <p className="text-base font-semibold text-text">{t('noPostsYet')}</p>
              <p className="text-sm text-text-muted">Hãy theo dõi thêm bạn bè để xem bài viết của họ ở đây!</p>
            </div>
          )}

          {posts.map((post) => post.contentType === 'share' ? (
            <FeedShareCard
              key={post.id}
              item={post}
              currentUserId={session!.user.id}
              onOriginalUpdated={mergeUpdatedPost}
              onOriginalDeleted={(postId) => setPosts((currentPosts) => currentPosts.filter((item) => item.share?.originalPost.id !== postId))}
            />
          ) : post.contentType === 'reel' ? <FeedReelCard key={post.id} item={post} /> : (
            <div key={post.id} className="flex flex-col gap-1">
              {post.isSuggested && <span className="px-2 text-xs font-semibold text-primary">{post.recommendationReason ?? t('suggestedReel')}</span>}
              <LivePostCard
                post={{ ...post, authorUserId: post.author.userId, contentType: 'standardPost' }}
                group={post.containerType === 'group' ? post.container : undefined}
                currentUserId={session!.user.id}
                onPostUpdated={mergeUpdatedPost}
                onPostDeleted={(postId) => {
                  newlyPostedRef.current.delete(postId)
                  setPosts((currentPosts) => currentPosts.filter((item) => item.id !== postId))
                }}
              />
            </div>
          ))}
          {isLoadingMore && <p role="status" className="py-3 text-center text-sm text-text-muted">{t('loading')}</p>}
          {loadMoreError && <PaginationControls hasMore={false} isLoading={isLoadingMore} error={loadMoreError} label={t('loadMorePosts')} onLoadMore={() => void loadFeed(nextCursor ?? undefined)} />}
          {autoLoadCursor !== null && <div ref={feedEndRef} className="h-px" aria-hidden="true" />}
        </div>
      </div>
    </div>
  )
}
