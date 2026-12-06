import { useCallback, useEffect, useRef, useState } from 'react'
import { Link, useNavigate, useSearchParams } from 'react-router-dom'
import { ApiError } from '../../api/client'
import { pagesApi, type Page, type PageInvitation } from '../../api/pages'

import PaginationControls from '../../shared/components/PaginationControls'
import { usePageImages } from './usePageImages'

const tabs = [
  { id: 'discover', label: 'Khám phá' },
  { id: 'following', label: 'Đang theo dõi' },
  { id: 'invitations', label: 'Lời mời' },
  { id: 'mine', label: 'Trang của bạn' },
] as const

type PageTab = (typeof tabs)[number]['id']

const emptyMessages: Record<PageTab, string> = {
  discover: 'Không tìm thấy Trang phù hợp.',
  following: 'Bạn chưa theo dõi Trang nào.',
  invitations: 'Bạn chưa có lời mời nhận vai trò.',
  mine: 'Bạn chưa quản lý Trang nào.',
}

const iconPaths = {
  discover: 'M15.5 8.5l-2.1 4.9-4.9 2.1 2.1-4.9 4.9-2.1ZM21 12a9 9 0 1 1-18 0 9 9 0 0 1 18 0Z',
  following: 'M6 4h12v17l-6-4-6 4V4Z',
  invitations: 'M3 6h18v12H3zM3 7l9 6 9-6',
  mine: 'M4 4h16v16H4zM8 8h8m-8 4h8m-8 4h5',
  search: 'M16 16l4 4m-3-9a6 6 0 1 1-12 0 6 6 0 0 1 12 0Z',
  add: 'M12 5v14M5 12h14',
} as const

function PageIcon({ name, className = 'size-4' }: { name: keyof typeof iconPaths; className?: string }) {
  return <svg viewBox="0 0 24 24" aria-hidden="true" className={className} fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round"><path d={iconPaths[name]} /></svg>
}

function PageCard({ page, pending, onFollow, onDismiss }: {
  page: Page
  pending: boolean
  onFollow?: () => void
  onDismiss?: () => void
}) {
  const destination = `/pages/${encodeURIComponent(page.username)}`
  const { avatarUrl, coverUrl } = usePageImages(page)
  return (
    <article className="group relative flex min-w-0 flex-col overflow-hidden rounded-xl border border-border bg-surface shadow-sm transition-colors hover:border-text-light/60">
      <Link to={destination} aria-label={page.name} className="grid h-32 w-full place-items-center overflow-hidden bg-linear-to-br from-primary/60 via-[#6d4cbf] to-[#e15f5f] text-white sm:h-36">
        {coverUrl ? <img src={coverUrl} alt="" loading="lazy" className="size-full object-cover" /> : <PageIcon name="mine" className="size-10" />}
      </Link>
      {onDismiss && <button type="button" onClick={onDismiss} aria-label={`Ẩn gợi ý ${page.name}`} className="absolute right-2 top-2 grid size-8 place-items-center rounded-full bg-black/55 text-lg text-white hover:bg-black/80">×</button>}
      <div className="flex min-h-25 flex-1 flex-col gap-3 p-3">
        <div className="flex items-start gap-2.5">
          <span aria-hidden="true" className="grid size-10 shrink-0 place-items-center overflow-hidden rounded-full bg-primary/20 text-sm font-bold text-text">
            {avatarUrl ? <img src={avatarUrl} alt="" loading="lazy" className="size-full object-cover" /> : page.name.slice(0, 2).toUpperCase()}
          </span>
          <div className="min-w-0">
            <Link to={destination} className="line-clamp-2 text-[15px] font-bold leading-5 text-text group-hover:underline">{page.name}</Link>
            <p className="mt-0.5 truncate text-xs font-medium text-text-muted">{page.category}</p>
            <p className="mt-1 text-xs text-text-muted">{page.followerCount.toLocaleString('vi-VN')} người theo dõi</p>
          </div>
        </div>
        {onFollow ? (
          <button type="button" aria-pressed={page.isFollowing} disabled={pending} onClick={onFollow} className={`mt-auto flex h-8 w-full items-center justify-center gap-1.5 rounded-md px-3 text-xs font-bold transition-colors disabled:opacity-60 ${page.isFollowing ? 'bg-surface-2 text-text hover:bg-surface-hover' : 'bg-primary/25 text-primary-light hover:bg-primary hover:text-white'}`}>
            <PageIcon name="following" />
            {pending ? 'Đang cập nhật…' : page.isFollowing ? 'Đang theo dõi' : 'Theo dõi'}
          </button>
        ) : <Link to={destination} className="mt-auto flex h-8 items-center justify-center gap-1.5 rounded-md bg-surface-2 px-3 text-xs font-bold text-text hover:bg-surface-hover"><PageIcon name="mine" />Xem Trang</Link>}
      </div>
    </article>
  )
}

export default function PagesPage() {
  const [searchParams, setSearchParams] = useSearchParams()
  const navigate = useNavigate()
  const selectedInviteId = searchParams.get('invite')
  const activeTab = selectedInviteId ? 'invitations' : tabs.find(({ id }) => id === searchParams.get('tab'))?.id ?? 'discover'
  const activeLabel = tabs.find(({ id }) => id === activeTab)?.label
  const selectedPageId = searchParams.get('pageId')
  const selectedPageUsername = searchParams.get('page')
  const [mine, setMine] = useState<Page[]>([])
  const [following, setFollowing] = useState<Page[]>([])
  const [discover, setDiscover] = useState<Page[]>([])
  const [invitations, setInvitations] = useState<PageInvitation[]>([])
  const [query, setQuery] = useState('')
  const [activeQuery, setActiveQuery] = useState('')
  const [cursors, setCursors] = useState<Partial<Record<PageTab, string | null>>>({})
  const [paginationError, setPaginationError] = useState<{ tab: PageTab; message: string } | null>(null)
  const [hiddenPages, setHiddenPages] = useState<string[]>([])
  const [updatingPageId, setUpdatingPageId] = useState<string | null>(null)
  const [isLoadingMore, setIsLoadingMore] = useState(false)
  const loadingMoreRef = useRef(false)
  const [error, setError] = useState<string | null>(null)
  const [isLoading, setIsLoading] = useState(true)
  const [resolvedInviteId, setResolvedInviteId] = useState<string | null>(null)
  const [respondingInviteId, setRespondingInviteId] = useState<string | null>(null)
  const loadRevisionRef = useRef(0)
  const selectedInviteRef = useRef<HTMLDivElement>(null)
  const focusedInviteIdRef = useRef<string | null>(null)

  const load = useCallback(async (search = '') => {
    const revision = ++loadRevisionRef.current
    setIsLoading(true)
    setActiveQuery(search)
    setPaginationError(null)
    setError(null)
    try {
      const [minePage, followingPage, discoverPage, invitationPage] = await Promise.all([
        pagesApi.mine(), pagesApi.following(), pagesApi.discover(search), pagesApi.invitationsMine(),
      ])
      if (revision !== loadRevisionRef.current) return
      const invitationItems = new Map(invitationPage.items.map((invitation) => [invitation.id, invitation]))
      let invitationCursor = invitationPage.nextCursor
      const visitedCursors = new Set<string>()
      while (selectedInviteId && !invitationItems.has(selectedInviteId) && invitationCursor && !visitedCursors.has(invitationCursor)) {
        visitedCursors.add(invitationCursor)
        const page = await pagesApi.invitationsMine(invitationCursor)
        if (revision !== loadRevisionRef.current) return
        page.items.forEach((invitation) => invitationItems.set(invitation.id, invitation))
        invitationCursor = page.nextCursor
      }
      if (selectedInviteId && !invitationItems.has(selectedInviteId) && selectedPageId) {
        try {
          const page = await pagesApi.get(selectedPageId)
          if (revision !== loadRevisionRef.current) return
          navigate(`/pages/${encodeURIComponent(page.username)}`, { replace: true })
          return
        } catch (requestError) {
          if (!(requestError instanceof ApiError) || (requestError.status !== 403 && requestError.status !== 404)) throw requestError
        }
      }
      if (revision !== loadRevisionRef.current) return
      setMine(minePage.items)
      setFollowing(followingPage.items)
      setDiscover(discoverPage.items)
      setInvitations([...invitationItems.values()])
      setCursors({
        mine: minePage.nextCursor, following: followingPage.nextCursor,
        discover: discoverPage.nextCursor, invitations: invitationCursor,
      })
      setResolvedInviteId(selectedInviteId)
    } catch (requestError) {
      if (revision === loadRevisionRef.current) setError(requestError instanceof ApiError ? requestError.message : 'Không thể tải danh sách Trang.')
    } finally {
      if (revision === loadRevisionRef.current) setIsLoading(false)
    }
  }, [selectedInviteId, selectedPageId, navigate])

  useEffect(() => {
    const timeoutId = window.setTimeout(() => { void load() }, 0)
    return () => { window.clearTimeout(timeoutId); loadRevisionRef.current += 1 }
  }, [load])

  useEffect(() => {
    if (!selectedInviteId) { focusedInviteIdRef.current = null; return }
    if (isLoading || focusedInviteIdRef.current === selectedInviteId || !selectedInviteRef.current) return
    selectedInviteRef.current.focus({ preventScroll: true })
    selectedInviteRef.current.scrollIntoView({ behavior: 'instant', block: 'center' })
    focusedInviteIdRef.current = selectedInviteId
  }, [selectedInviteId, isLoading, invitations])

  const search = (event: React.FormEvent<HTMLFormElement>) => {
    event.preventDefault()
    void load(query.trim())
  }

  const respond = async (invitation: PageInvitation, accept: boolean) => {
    if (respondingInviteId) return
    setRespondingInviteId(invitation.id)
    setError(null)
    try {
      if (accept) await pagesApi.acceptInvitation(invitation.id)
      else await pagesApi.declineInvitation(invitation.id)
      setInvitations((current) => current.filter((item) => item.id !== invitation.id))
      if (invitation.id === selectedInviteId) {
        if (accept) { navigate(`/pages/${encodeURIComponent(invitation.pageId)}`); return }
        setSearchParams((current) => {
          const next = new URLSearchParams(current)
          next.delete('invite')
          next.delete('page')
          next.delete('pageId')
          next.set('tab', 'invitations')
          return next
        }, { replace: true })
      }
      if (accept) await load(activeQuery)
    } catch (requestError) {
      setError(requestError instanceof ApiError ? requestError.message : 'Không thể cập nhật lời mời này.')
    } finally {
      setRespondingInviteId(null)
    }
  }

  const selectTab = (tab: PageTab) => {
    setSearchParams((current) => {
      const next = new URLSearchParams(current)
      if (tab !== 'invitations') {
        next.delete('invite')
        next.delete('page')
        next.delete('pageId')
      }
      if (tab === 'discover') next.delete('tab')
      else next.set('tab', tab)
      return next
    })
  }

  const loadMore = async () => {
    const cursor = cursors[activeTab]
    if (!cursor || loadingMoreRef.current || updatingPageId || respondingInviteId) return
    const revision = loadRevisionRef.current
    loadingMoreRef.current = true
    setIsLoadingMore(true)
    setPaginationError(null)
    try {
      if (activeTab === 'invitations') {
        const result = await pagesApi.invitationsMine(cursor)
        if (revision !== loadRevisionRef.current) return
        setInvitations((current) => [...new Map([...current, ...result.items].map((item) => [item.id, item])).values()])
        setCursors((current) => ({ ...current, invitations: result.nextCursor }))
      } else {
        const result = await (activeTab === 'discover' ? pagesApi.discover(activeQuery, cursor)
          : activeTab === 'following' ? pagesApi.following(cursor) : pagesApi.mine(cursor))
        if (revision !== loadRevisionRef.current) return
        const setPages = activeTab === 'discover' ? setDiscover : activeTab === 'following' ? setFollowing : setMine
        setPages((current) => [...new Map([...current, ...result.items].map((page) => [page.id, page])).values()])
        setCursors((current) => ({ ...current, [activeTab]: result.nextCursor }))
      }
    } catch (requestError) {
      if (revision === loadRevisionRef.current) {
        setPaginationError({ tab: activeTab, message: requestError instanceof ApiError ? requestError.message : 'Không thể tải thêm.' })
      }
    } finally {
      loadingMoreRef.current = false
      setIsLoadingMore(false)
    }
  }

  const toggleFollow = async (page: Page) => {
    if (updatingPageId || loadingMoreRef.current) return
    setUpdatingPageId(page.id)
    setError(null)
    try {
      if (page.isFollowing) await pagesApi.unfollow(page.id)
      else await pagesApi.follow(page.id)
      await load(activeQuery)
    } catch (requestError) {
      setError(requestError instanceof ApiError ? requestError.message : 'Không thể cập nhật trạng thái theo dõi.')
    } finally {
      setUpdatingPageId(null)
    }
  }

  const pages = activeTab === 'discover' ? discover.filter((page) => !hiddenPages.includes(page.id))
    : activeTab === 'following' ? following : mine

  return (
    <div className="min-h-screen bg-bg">
      <aside className="flex flex-col bg-surface px-3 py-3 lg:fixed lg:left-0 lg:top-14 lg:z-30 lg:h-[calc(100dvh-56px)] lg:w-75 lg:border-r lg:border-border">
        <h1 className="mb-3 flex items-center gap-2.5 px-1 font-heading text-xl font-extrabold text-text"><span className="grid size-10 place-items-center rounded-xl bg-primary/15 text-primary-light"><PageIcon name="mine" className="size-5" /></span>Trang</h1>
        <nav aria-label="Danh mục Trang" className="flex flex-wrap gap-1 lg:flex-col">
          {tabs.map(({ id, label }) => (
            <button key={id} type="button" aria-pressed={activeTab === id} onClick={() => selectTab(id)} className={`flex h-11 items-center gap-3 rounded-lg px-3 text-left text-sm font-bold transition-colors ${activeTab === id ? 'bg-bg text-text' : 'text-text-muted hover:bg-surface-2'}`}>
              <span className={`grid size-7 shrink-0 place-items-center rounded-full ${activeTab === id ? 'bg-primary text-white' : 'bg-surface-2 text-text-muted'}`}><PageIcon name={id} /></span>
              {label}
            </button>
          ))}
        </nav>
        <Link to="/pages/create" className="mt-2 flex h-9 items-center justify-center gap-1.5 rounded-md bg-primary/25 px-3 text-[13px] font-bold text-primary-light transition-colors hover:bg-primary hover:text-white"><PageIcon name="add" />Tạo Trang</Link>
      </aside>

      <main className="min-w-0 lg:ml-75">
      <div className="mx-auto w-full max-w-[1560px] space-y-4 px-3 py-4 sm:px-5 lg:px-7">
        <header className="flex flex-wrap items-center justify-between gap-3">
          <h2 className="font-heading text-2xl font-bold text-text">{activeTab === 'discover' ? 'Khám phá Trang' : activeLabel}</h2>
          {activeTab === 'discover' && (
            <form onSubmit={search} className="flex w-full gap-2 sm:w-auto">
              <div className="relative min-w-0 flex-1"><span className="pointer-events-none absolute left-3 top-1/2 -translate-y-1/2 text-text-muted"><PageIcon name="search" /></span><input type="search" aria-label="Tìm Trang" value={query} onChange={(event) => setQuery(event.target.value)} placeholder="Tên Trang hoặc danh mục" className="h-9 w-full rounded-full border border-border bg-surface pl-9 pr-3 text-sm text-text focus-visible:outline-primary" /></div>
              <button type="submit" className="rounded-full bg-primary px-4 text-sm font-semibold text-white">Tìm</button>
            </form>
          )}
        </header>
        {error && <p role="alert" className="rounded-lg border border-danger/40 bg-danger/10 p-3 text-sm text-danger">{error}</p>}
        {isLoading ? <p role="status" className="rounded-xl bg-surface p-4 text-sm text-text-muted">Đang tải…</p> : <>
          {activeTab === 'invitations' ? (
            <>
              {selectedInviteId && resolvedInviteId === selectedInviteId && !error && !invitations.some((invitation) => invitation.id === selectedInviteId) && <p role="status" className="rounded-lg border border-border bg-surface p-3 text-sm text-text-muted">Lời mời này đã được xử lý hoặc không còn khả dụng.</p>}
              {invitations.length > 0 ? <section className="rounded-xl border border-border bg-surface p-4"><h2 className="font-heading text-xl font-bold text-text">Lời mời vai trò</h2><div className="mt-3 flex flex-col gap-2">{invitations.map((invitation) => <div key={invitation.id} ref={invitation.id === selectedInviteId ? selectedInviteRef : undefined} tabIndex={invitation.id === selectedInviteId ? -1 : undefined} data-invitation-id={invitation.id} data-selected-invitation={invitation.id === selectedInviteId ? "true" : undefined} className={`flex scroll-mt-[calc(var(--app-header-height)+1rem)] flex-wrap items-center justify-between gap-3 rounded-lg p-3 text-sm text-text outline-primary ${invitation.id === selectedInviteId ? 'bg-primary/10 ring-2 ring-primary' : 'bg-surface-2'}`}><span className="min-w-0 flex-1">Bạn được mời quản lý {invitation.id === selectedInviteId && selectedPageUsername ? <strong className="[overflow-wrap:anywhere]">@{selectedPageUsername}</strong> : 'một Trang'} với vai trò <strong>{invitation.role}</strong>.</span><span className="flex gap-2"><button type="button" disabled={respondingInviteId !== null || isLoadingMore} onClick={() => void respond(invitation, true)} className="rounded-md border-0 bg-primary px-3 py-1.5 font-semibold text-white cursor-pointer disabled:cursor-wait disabled:opacity-60">{respondingInviteId === invitation.id ? 'Đang xử lý…' : 'Chấp nhận'}</button><button type="button" disabled={respondingInviteId !== null || isLoadingMore} onClick={() => void respond(invitation, false)} className="rounded-md border border-border bg-transparent px-3 py-1.5 text-text cursor-pointer disabled:cursor-wait disabled:opacity-60">Từ chối</button></span></div>)}</div></section>
                : <p className="rounded-xl border border-border bg-surface p-4 text-sm text-text-muted">{emptyMessages.invitations}</p>}
            </>
          ) : pages.length > 0 ? (
            <div className="grid grid-cols-1 gap-3 sm:grid-cols-2 xl:grid-cols-4 2xl:grid-cols-5">
              {pages.map((page) => (
                <PageCard key={page.id} page={page}
                  pending={updatingPageId !== null || isLoadingMore}
                  onFollow={activeTab === 'mine' ? undefined : () => void toggleFollow(page)}
                  onDismiss={activeTab === 'discover' ? () => setHiddenPages((current) => [...current, page.id]) : undefined}
                />
              ))}
            </div>
          ) : <p className="rounded-xl border border-border bg-surface p-4 text-sm text-text-muted">{emptyMessages[activeTab]}</p>}
          <PaginationControls hasMore={Boolean(cursors[activeTab])} isLoading={isLoadingMore} error={paginationError?.tab === activeTab ? paginationError.message : null} label="Xem thêm" onLoadMore={() => void loadMore()} />
        </>}
      </div>
      </main>
    </div>
  )
}
