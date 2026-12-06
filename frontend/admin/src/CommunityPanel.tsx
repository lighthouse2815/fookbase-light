import { useEffect, useState } from 'react'
import { adminApi, type AdminCommunity, type CommunityKind, type PagedResponse } from './api/admin'
import { ApiError } from './api/client'
import { ImageAvatar } from './ImageAvatar'
import ModerationReasonDialog from './ModerationReasonDialog'
import { ModerationHistory } from './ModerationHistory'
import { usePreferences } from './preferences'

export default function CommunityPanel({ kind }: { kind: CommunityKind }) {
  const { language, t } = usePreferences()
  const [query, setQuery] = useState('')
  const [filter, setFilter] = useState({ query: '', offset: 0 })
  const [page, setPage] = useState<PagedResponse<AdminCommunity> | null>(null)
  const [loading, setLoading] = useState(true)
  const [error, setError] = useState(false)
  const [historyId, setHistoryId] = useState<string | null>(null)
  const [selected, setSelected] = useState<AdminCommunity | null>(null)
  const [notice, setNotice] = useState<string | null>(null)
  const formatNumber = new Intl.NumberFormat(language)
  const isPage = kind === 'page'

  useEffect(() => {
    const controller = new AbortController()
    adminApi.getCommunities(kind, filter.query, filter.offset, controller.signal).then((response) => {
      if (controller.signal.aborted) return
      setPage(response)
    }).catch(() => {
      if (!controller.signal.aborted) setError(true)
    }).finally(() => {
      if (!controller.signal.aborted) setLoading(false)
    })
    return () => controller.abort()
  }, [kind, filter])

  const load = (nextQuery: string, offset = 0) => {
    setFilter({ query: nextQuery, offset })
    setLoading(true)
    setError(false)
    setHistoryId(null)
  }

  const updateRestriction = async (item: AdminCommunity, reason: string) => {
    const restricted = !item.moderationRestrictedAtUtc
    try {
      const action = await adminApi.setCommunityRestriction(kind, item.id, restricted, reason)
      setPage((current) => current && {
        ...current, items: current.items.map((row) => row.id === item.id
          ? { ...row, moderationRestrictedAtUtc: restricted ? action.createdAtUtc : null }
          : row),
      })
      setNotice(t('communityUpdated'))
    } catch (requestError) {
      if (requestError instanceof ApiError && (requestError.status === 409 || requestError.status === 404)) {
        load(filter.query, filter.offset)
        setSelected(null)
        setNotice(requestError.message)
        return
      }
      throw requestError
    }
  }

  const actionKey = (item: AdminCommunity) => item.moderationRestrictedAtUtc
    ? (isPage ? 'restorePage' : 'unlockGroup')
    : (isPage ? 'hidePage' : 'lockGroup')

  return (
    <section className="management-panel overflow-hidden" aria-label={t(isPage ? 'pages' : 'groups')}>
      <div className="flex flex-wrap items-center justify-between gap-3 border-b border-border p-4">
        <p className="text-sm text-text-muted">{page && !loading ? `${formatNumber.format(page.total)} ${t('results')}` : t('loadingCommunities')}</p>
        <form className="flex flex-wrap gap-2" onSubmit={(event) => { event.preventDefault(); setNotice(null); load(query.trim()) }}>
          <input type="search" aria-label={t('searchCommunities')} placeholder={t('searchCommunities')} maxLength={120}
            value={query} onChange={(event) => setQuery(event.target.value)} className="min-w-0 rounded-lg border border-border bg-surface-2 px-3 py-2 text-sm" />
          <button className="rounded-lg bg-primary px-3 py-2 text-sm font-semibold text-white">{t('search')}</button>
          <button type="button" className="refresh-button" onClick={() => { setNotice(null); load(filter.query, filter.offset) }}>{t('refresh')}</button>
        </form>
      </div>
      {notice && <p role="status" className="border-b border-border px-4 py-3 text-sm">{notice}</p>}
      {error ? (
        <div role="alert" className="flex flex-wrap items-center justify-between gap-2 p-4 text-sm text-danger">
          {t('unableLoadCommunities')} <button type="button" className="underline" onClick={() => load(filter.query, filter.offset)}>{t('retry')}</button>
        </div>
      ) : loading ? <p role="status" className="p-6 text-center text-sm text-text-muted">{t('loadingCommunities')}</p>
        : page?.items.length ? (
          <div className="divide-y divide-border">
            {page.items.map((item) => (
              <article key={item.id} className="p-4">
                <div className="flex flex-wrap justify-between gap-3">
                  <div className="flex min-w-0 items-center gap-3">
                    {isPage && <ImageAvatar name={item.name} avatarUrl={item.avatarUrl} />}
                    <div className="min-w-0">
                      <h2 className="break-words text-sm font-bold">{item.name}</h2>
                      {item.username && <p className="text-xs text-text-muted">@{item.username}</p>}
                      <div className="mt-1 flex flex-wrap gap-x-3 gap-y-1 text-xs text-text-muted">
                        <span>{t('owner')} <span title={item.ownerUserId ?? undefined}>{item.ownerUsername ? `@${item.ownerUsername}` : item.ownerUserId?.slice(0, 8) ?? '—'}</span></span>
                        <span>{formatNumber.format(item.audienceCount)} {t(isPage ? 'followers' : 'members')}</span>
                        <span>{t(isPage ? (item.isPublic ? 'publishedPage' : 'unpublishedPage') : (item.isPublic ? 'publicGroup' : 'privateGroup'))}</span>
                        {item.moderationRestrictedAtUtc && <span className="font-semibold text-warning">{t(isPage ? 'hiddenPage' : 'lockedGroup')}</span>}
                      </div>
                    </div>
                  </div>
                  <div className="flex flex-wrap items-start gap-2">
                    <button type="button" aria-expanded={historyId === item.id} onClick={() => setHistoryId(historyId === item.id ? null : item.id)}
                      className="rounded-lg border border-border px-3 py-1.5 text-xs font-semibold">{t('history')}</button>
                    <button type="button" onClick={() => { setNotice(null); setSelected(item) }}
                      className="rounded-lg bg-warning/15 px-3 py-1.5 text-xs font-semibold text-warning">{t(actionKey(item))}</button>
                  </div>
                </div>
                {historyId === item.id && <div className="mt-3"><ModerationHistory key={item.moderationRestrictedAtUtc ?? item.id} kind={kind} id={item.id} /></div>}
              </article>
            ))}
          </div>
        ) : <p className="p-6 text-center text-sm text-text-muted">{t('noCommunities')}</p>}
      {page && !loading && !error && (page.offset > 0 || page.offset + page.limit < page.total) && (
        <div className="flex justify-end gap-2 border-t border-border p-4">
          <button type="button" disabled={page.offset === 0} className="refresh-button disabled:opacity-60" onClick={() => load(filter.query, Math.max(0, page.offset - page.limit))}>{t('adPreviousPage')}</button>
          <button type="button" disabled={page.offset + page.limit >= page.total} className="refresh-button disabled:opacity-60" onClick={() => load(filter.query, page.offset + page.limit)}>{t('adNextPage')}</button>
        </div>
      )}
      {selected && <ModerationReasonDialog title={t(actionKey(selected))} target={selected.name}
        onClose={() => setSelected(null)} onSubmit={(reason) => updateRestriction(selected, reason)} />}
    </section>
  )
}
