import { useQuery } from '@tanstack/react-query'
import { Mascot } from 'page-mascot'
import { Link, useSearchParams } from 'react-router-dom'
import { birthdaysApi, resolveProfileImageUrl, type BirthdayFriend } from '../../api/users'

const upcomingDays = 7

const birthdayViews = [
  {
    id: 'today',
    label: 'Sinh nhật hôm nay',
    emptyMessage: 'Hôm nay không có bạn bè nào có sinh nhật.',
    load: (signal: AbortSignal) => birthdaysApi.getToday({ signal }),
  },
  {
    id: 'upcoming',
    label: 'Sinh nhật sắp đến',
    emptyMessage: 'Không có sinh nhật nào trong khoảng này.',
    load: (signal: AbortSignal) => birthdaysApi.getUpcoming(upcomingDays, { signal }),
  },
  {
    id: 'friends',
    label: 'Sinh nhật bạn bè',
    emptyMessage: 'Chưa có sinh nhật bạn bè để hiển thị.',
    load: (signal: AbortSignal) => birthdaysApi.getAll({ signal }),
  },
] as const

function BirthdayList({ items }: { items: BirthdayFriend[] }) {
  return (
    <ul className="divide-y divide-border border-t border-border">
      {items.map((item) => (
        <li key={item.userId}>
          <Link
            to={`/profile/${item.userId}`}
            className="flex items-center gap-3 px-4 py-3 text-text no-underline hover:bg-surface-2 focus-visible:outline-2 focus-visible:-outline-offset-2 focus-visible:outline-primary sm:px-6"
          >
            <span className="grid size-10 shrink-0 place-items-center overflow-hidden rounded-full bg-surface-2 text-sm font-semibold text-text-muted" aria-hidden="true">
              {item.avatarUrl ? (
                <img src={resolveProfileImageUrl(item.avatarUrl)} alt="" loading="lazy" className="size-full object-cover" />
              ) : item.displayName.slice(0, 2).toLocaleUpperCase('vi-VN')}
            </span>
            <span className="min-w-0 flex-1 truncate font-medium">{item.displayName}</span>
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
  const activeView = birthdayViews.find((view) => view.id === params.get('view')) ?? birthdayViews[0]
  const birthdays = useQuery({
    queryKey: ['birthdays', activeView.id],
    queryFn: ({ signal }) => activeView.load(signal),
  })

  return (
    <div className="mx-auto grid w-full max-w-5xl items-start gap-4 p-4 sm:p-6 md:grid-cols-[16rem_minmax(0,1fr)] md:gap-6">
      <aside className="rounded-xl border border-border bg-surface p-3 md:sticky md:top-[calc(var(--app-header-height)+1.5rem)]">
        <div className="flex items-center gap-3 px-2 pb-3">
          <Mascot
            directions="/mascots/bunny-directions.webp"
            reactions="/mascots/bunny-reactions.webp"
            size={48}
            label="Thỏ sinh nhật"
          />
          <h1 className="font-heading text-2xl font-bold text-text">Sinh nhật</h1>
        </div>
        <nav aria-label="Danh mục sinh nhật" className="flex flex-wrap gap-2 md:grid md:gap-1">
          {birthdayViews.map((view) => (
            <Link
              key={view.id}
              to={{ search: view.id === 'today' ? '' : `?view=${view.id}` }}
              aria-current={view.id === activeView.id ? 'page' : undefined}
              className={`flex min-h-11 items-center rounded-lg px-3 text-sm font-semibold no-underline focus-visible:outline-2 focus-visible:outline-primary ${view.id === activeView.id ? 'bg-primary/15 text-text' : 'text-text-muted hover:bg-surface-2 hover:text-text'}`}
            >
              {view.label}
            </Link>
          ))}
        </nav>
      </aside>

      <section aria-labelledby="birthdays-heading" className="min-w-0 overflow-hidden rounded-xl border border-border bg-surface">
        <header className="px-4 py-4 sm:px-6">
          <h2 id="birthdays-heading" className="font-heading text-xl font-semibold text-text">{activeView.label}</h2>
          {activeView.id === 'upcoming' && <p className="mt-1 text-sm text-text-muted">Trong {upcomingDays} ngày tới</p>}
        </header>

        {birthdays.isPending ? (
          <p role="status" className="border-t border-border px-4 py-6 text-sm text-text-muted sm:px-6">Đang tải sinh nhật…</p>
        ) : birthdays.isError && !birthdays.data ? (
          <div className="border-t border-border px-4 py-6 sm:px-6">
            <p role="alert" className="text-sm text-text">Không thể tải danh sách sinh nhật.</p>
            <button
              type="button"
              disabled={birthdays.isFetching}
              onClick={() => void birthdays.refetch()}
              className="mt-3 min-h-11 rounded-lg bg-surface-2 px-4 text-sm font-semibold text-text hover:bg-surface-3 focus-visible:outline-2 focus-visible:outline-primary disabled:opacity-60"
            >
              {birthdays.isFetching ? 'Đang tải…' : 'Thử lại'}
            </button>
          </div>
        ) : birthdays.data?.length ? (
          <BirthdayList items={birthdays.data} />
        ) : (
          <p className="border-t border-border px-4 py-6 text-sm text-text-muted sm:px-6">{activeView.emptyMessage}</p>
        )}
      </section>
    </div>
  )
}
