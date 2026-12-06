import { useInfiniteQuery } from '@tanstack/react-query'
import { useDeferredValue, useState } from 'react'
import { Link, useSearchParams } from 'react-router-dom'
import { birthdaysApi, resolveProfileImageUrl, type BirthdayFriend } from '../../api/users'
import { useAuth } from '../../auth/useAuth'
import PaginationControls from '../../shared/components/PaginationControls'
import EventIcon from '../events/EventIcon'
import '../events/events.css'

const upcomingDays = 7
const pageSize = 20

const birthdayViews = [
  {
    id: 'today',
    label: 'Sinh nhật hôm nay',
    navLabel: 'Hôm nay',
    icon: 'star',
    emptyMessage: 'Hôm nay không có bạn bè nào có sinh nhật.',
  },
  {
    id: 'upcoming',
    label: 'Sinh nhật sắp đến',
    navLabel: 'Sắp đến',
    icon: 'calendar',
    emptyMessage: 'Không có sinh nhật nào trong khoảng này.',
  },
  {
    id: 'friends',
    label: 'Sinh nhật bạn bè',
    navLabel: 'Bạn bè',
    icon: 'group',
    emptyMessage: 'Chưa có sinh nhật bạn bè để hiển thị.',
  },
] as const

function BirthdayList({ items }: { items: BirthdayFriend[] }) {
  return (
    <ul className="flex flex-col gap-2.5">
      {items.map((item) => (
        <li key={item.userId} className="event-card">
          <Link
            to={`/profile/${item.userId}`}
            className="flex h-full items-center gap-3 rounded-xl px-3 py-4 text-text no-underline hover:bg-surface-2"
          >
            <span className="grid size-10 shrink-0 place-items-center overflow-hidden rounded-full bg-surface-2 text-sm font-semibold text-text-muted" aria-hidden="true">
              {item.avatarUrl ? (
                <img src={resolveProfileImageUrl(item.avatarUrl)} alt="" loading="lazy" className="size-full object-cover" />
              ) : item.displayName.slice(0, 2).toLocaleUpperCase('vi-VN')}
            </span>
            <span className="min-w-0 flex-1 truncate font-medium" title={item.displayName}>{item.displayName}</span>
            <span className="shrink-0 rounded-full bg-surface-2 px-3 py-1 text-sm text-text-muted tabular-nums">
              {item.birthday.day}/{item.birthday.month}
            </span>
          </Link>
        </li>
      ))}
    </ul>
  )
}

export default function BirthdaysPage() {
  const [params] = useSearchParams()
  const [query, setQuery] = useState('')
  const activeView = birthdayViews.find((view) => view.id === params.get('view')) ?? birthdayViews[0]
  const { session } = useAuth()
  const search = useDeferredValue(query.trim())
  const birthdays = useInfiniteQuery({
    queryKey: ['birthdays', session?.user.id, activeView.id, search],
    initialPageParam: 0,
    queryFn: ({ signal, pageParam }) => birthdaysApi.getPage(activeView.id, pageParam, pageSize, search, upcomingDays, { signal }),
    getNextPageParam: (page) => {
      const nextOffset = page.offset + page.items.length
      return page.items.length > 0 && nextOffset < page.total ? nextOffset : undefined
    },
  })
  const items = [...new Map(birthdays.data?.pages.flatMap((page) =>
    page.items.map((item) => [item.userId, item] as const))).values()]
  const total = birthdays.data?.pages.at(-1)?.total ?? 0

  return (
    <div className="events-page">
      <aside className="events-sidebar">
        <h1>Sinh nhật</h1>
        <label className="events-search">
          <EventIcon name="search" />
          <span className="sr-only">Tìm tên bạn bè</span>
          <input type="search" placeholder="Tìm tên bạn bè" value={query} maxLength={100} onChange={(change) => setQuery(change.target.value)} />
        </label>
        <nav aria-label="Sinh nhật">
          {birthdayViews.map((view) => (
            <Link
              key={view.id}
              to={{ search: view.id === 'today' ? '' : `?view=${view.id}` }}
              className={`events-nav-item ${view.id === activeView.id ? 'is-active' : ''}`}
              aria-current={view.id === activeView.id ? 'page' : undefined}
            >
              <span className="events-nav-icon"><EventIcon name={view.icon} /></span>
              <span>{view.navLabel}</span>
            </Link>
          ))}
        </nav>
      </aside>

      <section className="events-content" aria-labelledby="birthdays-heading">
        <div className="events-panel">
          <header className="events-heading">
            <h2 id="birthdays-heading">{activeView.label}</h2>
            {birthdays.data && <span>{total} {search ? 'kết quả' : 'sinh nhật'}</span>}
          </header>
          {activeView.id === 'upcoming' && <p className="mt-1 text-sm text-text-muted">Trong {upcomingDays} ngày tới</p>}

          <div className="mt-5" aria-live="polite" aria-busy={birthdays.isFetching}>
            {birthdays.isPending ? (
              <div className="events-empty" role="status"><p>Đang tải sinh nhật…</p></div>
            ) : birthdays.isError && !birthdays.data ? (
              <div className="events-empty" role="alert">
                <p>Không thể tải danh sách sinh nhật.</p>
                <button type="button" className="event-button" disabled={birthdays.isFetching} onClick={() => void birthdays.refetch()}>Thử lại</button>
              </div>
            ) : items.length > 0 ? (
              <>
                <BirthdayList items={items} />
                <div className="mt-4">
                  <PaginationControls hasMore={birthdays.hasNextPage} isLoading={birthdays.isFetching}
                    error={birthdays.isFetchNextPageError ? 'Không thể tải thêm sinh nhật.' : null}
                    label="Xem thêm sinh nhật" onLoadMore={() => void birthdays.fetchNextPage()} />
                </div>
              </>
            ) : (
              <div className="events-empty">
                <span className="events-empty-icon"><EventIcon name={search ? 'search' : activeView.icon} /></span>
                <p>{search ? 'Không tìm thấy bạn bè khớp với tên đã nhập.' : activeView.emptyMessage}</p>
                {search && <button type="button" className="event-button" onClick={() => setQuery('')}>Xóa tìm kiếm</button>}
              </div>
            )}
          </div>
        </div>
      </section>
    </div>
  )
}
