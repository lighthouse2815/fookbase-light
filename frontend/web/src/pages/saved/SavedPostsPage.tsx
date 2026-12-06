import { useEffect, useState } from 'react'
import { useInfiniteQuery, useMutation, useQueryClient, type InfiniteData } from '@tanstack/react-query'
import { useSearchParams } from 'react-router-dom'
import { ApiError } from '../../api/client'
import { postsApi, type SavedPostsPage as SavedPostsResult } from '../../api/posts'
import { useAuth } from '../../auth/useAuth'
import PaginationControls from '../../shared/components/PaginationControls'
import { showToast } from '../../shared/toastState'
import PostActionsMenu from '../feed/components/PostActionsMenu'
import ShareDialog from '../feed/components/ShareDialog'
import SavedCollectionDialog from './SavedCollectionDialog'
import SavedIcon from './SavedIcon'
import SavedPostCard from './SavedPostCard'
import { readSavedCollections, type SavedCollection } from './savedCollections'
import './savedPosts.css'

const filters = {
  all: 'Tất cả nội dung',
  media: 'Có ảnh hoặc video',
  text: 'Chỉ văn bản',
  reels: 'Thước phim',
} as const
type Filter = keyof typeof filters
type SavedDialog = { type: 'collection'; postId?: string } | { type: 'share'; postId: string }

export default function SavedPostsPage() {
  const { session } = useAuth()
  return session ? <SavedPostsLibrary key={session.user.id} userId={session.user.id} /> : null
}

function SavedPostsLibrary({ userId }: { userId: string }) {
  const [params, setParams] = useSearchParams()
  const [filter, setFilter] = useState<Filter>('all')
  const [dialog, setDialog] = useState<SavedDialog | null>(null)
  const storageKey = `fookbase.saved.collections.${userId}`
  const [collections, setCollections] = useState(() => readSavedCollections(storageKey))
  const selected = collections.find((collection) => collection.id === params.get('collection'))
  const cache = useQueryClient()
  const queryKey = ['saved-posts', userId]
  const query = useInfiniteQuery({
    queryKey,
    initialPageParam: undefined as string | undefined,
    queryFn: ({ pageParam, signal }) => postsApi.getSaved(pageParam, 20, signal),
    getNextPageParam: (page) => page.nextCursor ?? undefined,
  })

  useEffect(() => {
    const sync = (event: StorageEvent) => {
      if (event.key === storageKey || event.key === null) setCollections(readSavedCollections(storageKey))
    }
    window.addEventListener('storage', sync)
    return () => window.removeEventListener('storage', sync)
  }, [storageKey])

  const selectCollection = (id?: string) => {
    setParams(id ? { collection: id } : {})
    setFilter('all')
    window.scrollTo(0, 0)
  }

  const updateCollections = (update: (current: SavedCollection[]) => SavedCollection[]) => {
    const current = readSavedCollections(storageKey)
    const next = update(current)
    try {
      if (next !== current) localStorage.setItem(storageKey, JSON.stringify(next))
      setCollections(next)
      return true
    } catch {
      showToast('Không thể lưu bộ sưu tập trên trình duyệt này.')
      return false
    }
  }

  const createCollection = (name: string) => {
    const postId = dialog?.type === 'collection' ? dialog.postId : undefined
    const collection = { id: crypto.randomUUID(), name, postIds: postId ? [postId] : [] }
    if (updateCollections((current) => [...current, collection])) {
      setDialog(null)
      if (!postId) selectCollection(collection.id)
      showToast(postId ? 'Đã tạo bộ sưu tập và thêm nội dung.' : 'Đã tạo bộ sưu tập.', 'success')
    }
  }

  const toggleCollection = (collectionId: string, checked: boolean) => {
    const postId = dialog?.type === 'collection' ? dialog.postId : undefined
    if (!postId) return
    updateCollections((current) => current.map((collection) => collection.id === collectionId
      ? { ...collection, postIds: checked ? [...new Set([...collection.postIds, postId])] : collection.postIds.filter((id) => id !== postId) }
      : collection))
  }

  const remove = useMutation({
    mutationFn: postsApi.removeSaved,
    onSuccess: async (_, postId) => {
      await cache.cancelQueries({ queryKey })
      cache.setQueryData<InfiniteData<SavedPostsResult>>(queryKey, (data) => data && ({
        ...data,
        pages: data.pages.map((page) => ({ ...page, items: page.items.filter((post) => post.id !== postId) })),
      }))
      updateCollections((current) => current.some((collection) => collection.postIds.includes(postId))
        ? current.map((collection) => ({ ...collection, postIds: collection.postIds.filter((id) => id !== postId) }))
        : current)
      showToast('Đã bỏ lưu nội dung.', 'success')
    },
    onError: (reason) => showToast(reason instanceof ApiError ? reason.message : 'Không thể bỏ lưu nội dung.'),
  })

  const posts = new Map(query.data?.pages.flatMap((page) => page.items).map((post) => [post.id, post]))
  const assignedIds = new Set(collections.flatMap((collection) => collection.postIds))
  const selectedIds = new Set(selected?.postIds)
  const visiblePosts = [...posts.values()].filter((post) => {
    if (selected && !selectedIds.has(post.id)) return false
    const isReel = post.contentType === 'reel'
    const hasMedia = isReel || post.mediaIds.length > 0
    if (filter === 'media') return hasMedia
    if (filter === 'text') return !hasMedia
    if (filter === 'reels') return isReel
    return true
  })
  const hasUnloadedCollectionPosts = selected?.postIds.some((id) => !posts.has(id)) ?? false
  const { fetchNextPage, hasNextPage, isFetching, isFetchNextPageError, isPending } = query
  const canLoadMore = hasNextPage && (!selected || hasUnloadedCollectionPosts)
  const isFindingPosts = canLoadMore && !isFetchNextPageError &&
    (Boolean(selected) || (filter !== 'all' && visiblePosts.length === 0))
  const error = query.error && !isFetchNextPageError
    ? query.error instanceof ApiError ? query.error.message : 'Không thể tải mục đã lưu.'
    : null

  useEffect(() => {
    if (isFindingPosts && !isFetching && !error) void fetchNextPage({ cancelRefetch: false })
  }, [error, fetchNextPage, isFetching, isFindingPosts])

  const emptyTitle = filter !== 'all'
    ? 'Chưa có mục phù hợp'
    : selected ? 'Bộ sưu tập chưa có nội dung' : 'Chưa có mục đã lưu'

  return (
    <div className="saved-library">
      <aside className="saved-sidebar" aria-labelledby="saved-heading">
        <h1 id="saved-heading"><span className="saved-heading-icon"><SavedIcon name="bookmark" /></span> Đã lưu</h1>
        <nav aria-label="Mục đã lưu" className="saved-navigation">
          <button type="button" className="saved-nav-item" aria-current={selected ? undefined : 'page'} onClick={() => selectCollection()}>
            <SavedIcon name="bookmark" /> Tất cả mục đã lưu
          </button>
          <div className="saved-collections">
            <h2>Bộ sưu tập của tôi</h2>
            <div className="saved-collection-list">
              {collections.map((collection) => (
                <button key={collection.id} type="button" className="saved-nav-item" aria-current={selected?.id === collection.id ? 'page' : undefined} onClick={() => selectCollection(collection.id)}>
                  <SavedIcon name="folder" /> <span>{collection.name}</span>
                </button>
              ))}
            </div>
            <button type="button" className="saved-create" onClick={() => setDialog({ type: 'collection' })}>
              <SavedIcon name="plus" /> Tạo bộ sưu tập
            </button>
          </div>
        </nav>
      </aside>

      <section className="saved-content" aria-labelledby="saved-list-heading" aria-busy={isFetching}>
        <header className="saved-toolbar">
          <h2 id="saved-list-heading">{selected?.name ?? 'Tất cả mục đã lưu'}</h2>
          <div className="saved-filter">
            <PostActionsMenu label="Lọc mục đã lưu" icon={<><SavedIcon name="filter" /><span>{filter === 'all' ? 'Bộ lọc' : filters[filter]}</span></>}>
              {(Object.keys(filters) as Filter[]).map((option) => (
                <button key={option} type="button" role="menuitemradio" aria-checked={filter === option} className="saved-menu-item" onClick={() => setFilter(option)}>
                  <span className="size-5 shrink-0">{filter === option && <SavedIcon name="check" />}</span>{filters[option]}
                </button>
              ))}
            </PostActionsMenu>
          </div>
        </header>

        {error && <div role="alert" className="saved-alert">
          <p>{error}</p><button type="button" onClick={() => void query.refetch()}>Thử lại</button>
        </div>}

        {isPending && (
          <div className="saved-list" role="status" aria-label="Đang tải mục đã lưu">
            {[0, 1, 2].map((index) => <div key={index} className="saved-skeleton" aria-hidden="true"><span /><span /></div>)}
          </div>
        )}

        {!isPending && !error && !isFetchNextPageError && visiblePosts.length === 0 && (
          <div className="saved-empty">
            <span><SavedIcon name={selected ? 'folder' : 'bookmark'} /></span>
            <h3>{isFindingPosts ? 'Đang tìm mục đã lưu…' : emptyTitle}</h3>
            {filter === 'all' && !isFindingPosts && (
              <p>{selected ? 'Bạn có thể thêm nội dung từ danh sách Đã lưu.' : 'Lưu bài viết hoặc thước phim để xem lại tại đây.'}</p>
            )}
          </div>
        )}

        {visiblePosts.length > 0 && <div className="saved-list">
          {visiblePosts.map((post) => (
            <SavedPostCard
              key={post.id}
              post={post}
              userId={userId}
              inCollection={assignedIds.has(post.id)}
              removing={remove.isPending}
              onOrganize={() => setDialog({ type: 'collection', postId: post.id })}
              onShare={() => setDialog({ type: 'share', postId: post.id })}
              onRemove={() => remove.mutate(post.id)}
            />
          ))}
        </div>}

        {canLoadMore && <div className="saved-pagination">
          <PaginationControls
            hasMore={!isFetchNextPageError}
            isLoading={query.isFetchingNextPage || isFindingPosts}
            error={isFetchNextPageError ? query.error?.message ?? 'Không thể tải thêm mục đã lưu.' : null}
            label="Tải thêm mục đã lưu"
            onLoadMore={() => { if (!isFetching) void fetchNextPage({ cancelRefetch: false }) }}
          />
        </div>}
      </section>

      {dialog?.type === 'collection' && (
        <SavedCollectionDialog
          collections={collections}
          postId={dialog.postId}
          onClose={() => setDialog(null)}
          onCreate={createCollection}
          onToggle={toggleCollection}
        />
      )}
      {dialog?.type === 'share' && <ShareDialog postId={dialog.postId} onClose={() => setDialog(null)} onShared={() => showToast('Đã chia sẻ nội dung.', 'success')} />}
    </div>
  )
}
