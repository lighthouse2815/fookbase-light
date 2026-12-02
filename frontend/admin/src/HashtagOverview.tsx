import { useEffect, useState } from 'react'
import { adminApi, type HashtagCount } from './api/admin'
import { usePreferences } from './preferences'

export default function HashtagOverview({ days, refreshedAt, onDaysChange }: {
  days: number
  refreshedAt: number
  onDaysChange: (days: number) => void
}) {
  const { language, t } = usePreferences()
  const [response, setResponse] = useState<{ days: number; refreshedAt: number; tags: HashtagCount[] | null } | null>(null)
  const [retry, setRetry] = useState(0)
  const current = response?.days === days && response.refreshedAt === refreshedAt ? response : null

  useEffect(() => {
    const controller = new AbortController()
    adminApi.getTopHashtags(days, controller.signal).then((tags) => {
      if (!controller.signal.aborted) setResponse({ days, refreshedAt, tags })
    }).catch(() => {
      if (!controller.signal.aborted) setResponse({ days, refreshedAt, tags: null })
    })
    return () => controller.abort()
  }, [days, refreshedAt, retry])

  return (
    <section className="dashboard-panel" aria-labelledby="hashtags-title">
      <div className="panel-heading">
        <div>
          <h2 id="hashtags-title">{t('topHashtags')}</h2>
          <p>{t('hashtagDescription')}</p>
        </div>
        <div className="period-control" role="group" aria-label={t('dateRange')}>
          {[7, 30].map((value) => (
            <button key={value} type="button" aria-pressed={days === value} onClick={() => onDaysChange(value)}>
              {value} {t('days')}
            </button>
          ))}
        </div>
      </div>
      {!current ? <p className="mt-4 text-sm text-text-muted" role="status">{t('loadingHashtags')}</p>
        : !current.tags ? <p className="mt-4 text-sm text-danger" role="alert">{t('unableLoadHashtags')} <button type="button" className="underline" onClick={() => { setResponse(null); setRetry(retry + 1) }}>{t('retry')}</button></p>
          : current.tags.length === 0 ? <p className="mt-4 text-sm text-text-muted">{t('noHashtags')}</p> : (
            <table className="mt-3 w-full table-fixed text-left text-sm">
              <thead className="border-b border-border text-text-muted"><tr><th scope="col" className="py-2">Hashtag</th><th scope="col" className="w-36 py-2 text-right">{t('hashtagPosts')}</th></tr></thead>
              <tbody className="divide-y divide-border">{current.tags.map((tag) => (
                <tr key={tag.tag}><th scope="row" className="break-all py-2 pr-4 font-medium">#{tag.displayName}</th>
                  <td className="py-2 text-right tabular-nums">{tag.postCount.toLocaleString(language)}</td></tr>
              ))}</tbody>
            </table>
          )}
    </section>
  )
}
