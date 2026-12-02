import { useEffect, useState } from 'react'
import { adminApi, type CommunityKind, type ModerationAction } from './api/admin'
import { usePreferences } from './preferences'

export function ModerationHistoryList({ items }: { items: ModerationAction[] }) {
  const { language, t } = usePreferences()
  const format = new Intl.DateTimeFormat(language, { dateStyle: 'medium', timeStyle: 'short' })

  if (items.length === 0) return <p className="text-sm text-text-muted">{t('noModerationHistory')}</p>

  return (
    <ul className="divide-y divide-border">
      {items.map((item) => (
        <li key={item.id} className="grid gap-1 py-2 text-sm">
          <p className="font-semibold">{t(item.actionType) ?? item.actionType}</p>
          <p className="whitespace-pre-wrap break-words text-text-muted">{item.reason}</p>
          {item.internalNote && <p className="whitespace-pre-wrap break-words text-text-muted">{item.internalNote}</p>}
          <div className="flex flex-wrap gap-x-2 text-xs text-text-muted">
            <time dateTime={item.createdAtUtc}>{format.format(new Date(item.createdAtUtc))}</time>
            <span title={item.moderatorUserId}>{t('moderator')} {item.moderatorUserId.slice(0, 8)}…</span>
          </div>
        </li>
      ))}
    </ul>
  )
}

export function ModerationHistory({ kind, id }: { kind: CommunityKind | 'user'; id: string }) {
  const { t } = usePreferences()
  const [items, setItems] = useState<ModerationAction[]>([])
  const [nextCursor, setNextCursor] = useState<string | null>(null)
  const [filter, setFilter] = useState<{ cursor?: string }>({})
  const [loading, setLoading] = useState(true)
  const [error, setError] = useState(false)

  useEffect(() => {
    const controller = new AbortController()
    const request = kind === 'user'
      ? adminApi.getUserHistory(id, filter.cursor, controller.signal)
      : adminApi.getCommunityHistory(kind, id, filter.cursor, controller.signal)
    request.then((response) => {
      if (controller.signal.aborted) return
      setItems((current) => filter.cursor ? [...current, ...response.items] : response.items)
      setNextCursor(response.nextCursor)
    }).catch(() => {
      if (!controller.signal.aborted) setError(true)
    }).finally(() => {
      if (!controller.signal.aborted) setLoading(false)
    })
    return () => controller.abort()
  }, [kind, id, filter])

  const load = (cursor?: string) => {
    setLoading(true)
    setError(false)
    setFilter({ cursor })
  }

  return (
    <div className="rounded-lg border border-border bg-surface-2 p-3">
      {(items.length > 0 || (!loading && !error)) && <ModerationHistoryList items={items} />}
      {loading && <p className="text-sm text-text-muted" role="status">{t('loadingHistory')}</p>}
      {error && <p className="text-sm text-danger" role="alert">{t('unableLoadHistory')} <button type="button" className="underline" onClick={() => load(filter.cursor)}>{t('retry')}</button></p>}
      {nextCursor && !error && <button type="button" disabled={loading} className="refresh-button mt-2 disabled:opacity-60" onClick={() => load(nextCursor)}>{t('loadMore')}</button>}
    </div>
  )
}
