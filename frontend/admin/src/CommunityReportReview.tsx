import { useEffect, useState } from 'react'
import { adminApi, type ReportDetail, type ReportStatus } from './api/admin'
import { ModerationHistoryList } from './ModerationHistory'
import ModerationReasonDialog from './ModerationReasonDialog'
import { usePreferences } from './preferences'

interface Props {
  id: string
  targetType: 'page' | 'group'
  status: ReportStatus
  onResolved: () => void
}

export default function CommunityReportReview({ id, targetType, status, onResolved }: Props) {
  const { language, t } = usePreferences()
  const [expanded, setExpanded] = useState(false)
  const [confirming, setConfirming] = useState(false)
  const [revision, setRevision] = useState(0)
  const [result, setResult] = useState<{ detail?: ReportDetail; error?: boolean } | null>(null)
  const action = t(targetType === 'page' ? 'hidePage' : 'lockGroup')
  const canRestrict = status === 'pending' || status === 'reviewed'

  useEffect(() => {
    if (!expanded) return
    const controller = new AbortController()
    adminApi.getReport(id, controller.signal).then((detail) => {
      if (!controller.signal.aborted) setResult({ detail })
    }).catch(() => {
      if (!controller.signal.aborted) setResult({ error: true })
    })
    return () => controller.abort()
  }, [id, expanded, revision])

  const restrict = async (reason: string) => {
    await adminApi.restrictReportedCommunity(id, reason)
    setResult(null)
    setRevision((current) => current + 1)
    onResolved()
  }

  return (
    <div className="mt-3">
      <button type="button" aria-expanded={expanded} onClick={() => { setResult(null); setExpanded(!expanded) }}
        className="rounded-lg border border-border px-3 py-1.5 text-xs font-semibold">{t('reviewCommunityReport')}</button>
      {expanded && (
        <div className="mt-2 rounded-lg border border-border bg-surface-2 p-3">
          {!result ? <p className="text-sm text-text-muted" role="status">{t('loadingReports')}</p>
            : result.error ? <p className="text-sm text-danger" role="alert">{t('unableReports')} <button type="button" className="underline" onClick={() => { setResult(null); setRevision(revision + 1) }}>{t('retry')}</button></p>
              : result.detail && <>
                <p className="break-words text-sm font-bold">{result.detail.targetPreview ?? t('unavailableCommunity')}</p>
                <p className="text-xs text-text-muted">{result.detail.reportCount.toLocaleString(language)} {t('reports').toLowerCase()}</p>
                {canRestrict && result.detail.targetPreview && (
                  <button type="button" onClick={() => setConfirming(true)}
                    className="mt-2 rounded-lg bg-danger/15 px-3 py-1.5 text-xs font-semibold text-danger">{action}</button>
                )}
                <h3 className="mb-1 mt-3 text-sm font-semibold">{t('history')}</h3>
                <ModerationHistoryList items={result.detail.recentActions} />
              </>}
        </div>
      )}
      {confirming && result?.detail?.targetPreview && <ModerationReasonDialog title={action} target={result.detail.targetPreview}
        onClose={() => setConfirming(false)} onSubmit={restrict} />}
    </div>
  )
}
