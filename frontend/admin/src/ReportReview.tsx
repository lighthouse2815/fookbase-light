import { useEffect, useState } from 'react'
import AdminConfirmDialog from './AdminConfirmDialog'
import { adminApi, type ReportDetail } from './api/admin'
import { ApiError } from './api/client'
import { ModerationHistoryList } from './ModerationHistory'
import ModerationReasonDialog from './ModerationReasonDialog'
import SuspensionDurationField from './SuspensionDurationField'
import { usePreferences } from './preferences'

interface Props {
  id: string
  reportId: string
  working: boolean
  onWorkingChange: (working: boolean) => void
  onUpdated: () => void
}

interface ReportConfirmation {
  title: string
  description: string
  tone?: 'danger'
  askDuration?: boolean
  submit: (fields: FormData) => Promise<unknown>
}

export default function ReportReview({ id, reportId, working, onWorkingChange, onUpdated }: Props) {
  const { language, t } = usePreferences()
  const [revision, setRevision] = useState(0)
  const [detail, setDetail] = useState<ReportDetail | null>(null)
  const [loadError, setLoadError] = useState(false)
  const [actionError, setActionError] = useState<string | null>(null)
  const [confirmation, setConfirmation] = useState<ReportConfirmation | null>(null)
  const [confirmingRestriction, setConfirmingRestriction] = useState(false)
  const [removedPostId, setRemovedPostId] = useState<string | null>(null)

  useEffect(() => {
    const controller = new AbortController()
    void adminApi.getReport(reportId, controller.signal).then((result) => {
      if (!controller.signal.aborted) setDetail(result)
    }).catch(() => {
      if (!controller.signal.aborted) setLoadError(true)
    })
    return () => controller.abort()
  }, [reportId, revision])

  const reload = () => {
    setDetail(null)
    setLoadError(false)
    setRevision((current) => current + 1)
  }

  const reportUpdated = () => {
    reload()
    onUpdated()
  }

  const run = async (submit: () => Promise<unknown>) => {
    if (working) return
    onWorkingChange(true)
    setActionError(null)
    try {
      await submit()
      setConfirmation(null)
      reportUpdated()
    } catch (error) {
      setActionError(error instanceof ApiError ? error.message : t('unableUpdateReport'))
    } finally {
      onWorkingChange(false)
    }
  }

  const openConfirmation = (action: ReportConfirmation) => {
    setActionError(null)
    setConfirmation(action)
  }

  const restrict = async (reason: string) => {
    onWorkingChange(true)
    try {
      await adminApi.restrictReportedCommunity(reportId, reason)
      reportUpdated()
    } finally {
      onWorkingChange(false)
    }
  }

  const restrictionLabel = t(detail?.targetType === 'page' ? 'hidePage' : 'lockGroup')
  const isPending = detail?.status === 'pending'
  const isReviewed = detail?.status === 'reviewed'
  const isPost = detail?.targetType === 'post'
  const canDeletePost = isPost && detail.targetPreview !== null
  const postWasRemoved = isPost && removedPostId === detail.targetId
  const canRestrict = (detail?.targetType === 'page' || detail?.targetType === 'group')
    && (isPending || detail.status === 'reviewed') && !!detail.targetPreview
  const targetPreview = detail?.targetPreview?.trim()
  const postMedia = detail?.postMedia ?? []
  const actionClass = 'rounded-lg border border-border px-3 py-1.5 text-xs font-semibold disabled:opacity-60'

  return (
    <div id={id} aria-busy={working} className="mt-3 rounded-lg border border-border bg-surface-2 p-3">
      {loadError ? (
        <p className="text-sm text-danger" role="alert">
          {t('unableLoadReportDetails')} <button type="button" className="underline" onClick={reload}>{t('retry')}</button>
        </p>
      ) : !detail ? (
        <p className="text-sm text-text-muted" role="status">{t('loadingReportDetails')}</p>
      ) : (
        <>
          <section>
            <h3 className="text-sm font-semibold">{t('reportNarrative')}</h3>
            <p className="mt-1 text-sm">{t('reason')}: {detail.reason}</p>
            <p className="mt-1 whitespace-pre-wrap text-sm text-text-muted [overflow-wrap:anywhere]">
              {detail.details?.trim() || t('noReportNarrative')}
            </p>
          </section>
          <section className="mt-4 border-t border-border pt-3">
            <h3 className="text-sm font-semibold">{t(isPost ? 'reportedPost' : 'reportedTarget')}</h3>
            {(targetPreview || postMedia.length === 0) && (
              <p className="mt-1 whitespace-pre-wrap text-sm text-text-muted [overflow-wrap:anywhere]">
                {detail.targetType === 'user' && targetPreview && '@'}
                {targetPreview || t(isPost && detail.targetPreview !== null ? 'reportedPostNoText' : 'reportedTargetUnavailable')}
              </p>
            )}
            {postMedia.length > 0 && (
              <ul className="mt-3 grid gap-3 sm:grid-cols-2">
                {postMedia.map((media, index) => (
                  <li key={media.mediaId} className="min-w-0">
                    {media.mediaType === 'video' ? (
                      <video src={media.url} controls playsInline preload="metadata"
                        aria-label={`${t('reportedPostVideo')} ${index + 1}`}
                        className="w-full rounded-lg" />
                    ) : (
                      <a href={media.url} target="_blank" rel="noopener noreferrer" className="block">
                        <img src={media.url} loading="lazy" alt={`${t('reportedPostImage')} ${index + 1}`}
                          className="max-h-80 w-full rounded-lg object-contain" />
                      </a>
                    )}
                  </li>
                ))}
              </ul>
            )}
          </section>
          <p className="mt-2 text-xs text-text-muted">{t('reportsForTarget').replace('{count}', detail.reportCount.toLocaleString(language))}</p>
          <h3 className="mb-1 mt-4 text-sm font-semibold">{t('recentModerationHistory')}</h3>
          <ModerationHistoryList items={detail.recentActions} />

          {postWasRemoved && <p role="status" className="mt-2 text-sm text-text-muted">{t('postRemoved')}</p>}
          {(isPending || isReviewed || (canDeletePost && !postWasRemoved)) && (
            <div className="mt-3 flex flex-wrap gap-2 border-t border-border pt-3">
              {isPending && (detail.targetType === 'user' || isPost) && (
                <>
                  <button type="button" aria-haspopup="dialog" disabled={working} className={actionClass}
                    onClick={() => openConfirmation({ title: t('warn'), description: t('warnConfirm'), submit: () => adminApi.warnReportedUser(reportId) })}>
                    {t('warn')}
                  </button>
                  <button type="button" aria-haspopup="dialog" disabled={working} className={`${actionClass} text-warning`}
                    onClick={() => openConfirmation({ title: t('suspend'), description: t('suspendConfirm'), askDuration: true,
                      submit: (fields) => adminApi.suspendReportedUser(reportId, Number(fields.get('durationHours'))) })}>
                    {t('suspend')}
                  </button>
                </>
              )}
              {isPending && canDeletePost && (
                <button type="button" aria-haspopup="dialog" disabled={working} className={`${actionClass} text-danger`}
                  onClick={() => openConfirmation({ title: t('removePostAndReview'), description: t('removePostConfirm'),
                    tone: 'danger', submit: () => adminApi.removeReportedContent(reportId) })}>
                  {t('removePostAndReview')}
                </button>
              )}
              {canDeletePost && !postWasRemoved && (
                <button type="button" aria-haspopup="dialog" disabled={working} className={`${actionClass} text-danger`}
                  onClick={() => openConfirmation({ title: t('removePost'), description: t('removePostOnlyConfirm'), tone: 'danger',
                    submit: async () => {
                      try { await adminApi.deletePost(detail.targetId) }
                      catch (error) { if (!(error instanceof ApiError) || error.status !== 404) throw error }
                      setRemovedPostId(detail.targetId)
                    } })}>
                  {t('removePost')}
                </button>
              )}
              {isPending && <button type="button" disabled={working} className={actionClass}
                onClick={() => void run(() => adminApi.updateReportStatus(reportId, 'reviewed'))}>{t('markReviewed')}</button>}
              {isReviewed && <button type="button" disabled={working} className={actionClass}
                onClick={() => void run(() => adminApi.updateReportStatus(reportId, 'resolved'))}>{t('resolve')}</button>}
              {canRestrict && (
                <button type="button" disabled={working} className={`${actionClass} text-danger`} onClick={() => setConfirmingRestriction(true)}>{restrictionLabel}</button>
              )}
              {isPending && (
                <button type="button" aria-haspopup="dialog" disabled={working} className={actionClass}
                  onClick={() => openConfirmation({ title: t('dismiss'), description: t('dismissConfirm'), submit: () => adminApi.dismissReport(reportId) })}>
                  {t('dismiss')}
                </button>
              )}
            </div>
          )}
          {actionError && !confirmation && <p className="mt-2 text-sm text-danger" role="alert">{actionError}</p>}
          {confirmation && <AdminConfirmDialog title={confirmation.title} description={confirmation.description}
            tone={confirmation.tone} saving={working} error={actionError} onClose={() => setConfirmation(null)}
            onConfirm={(fields) => void run(() => confirmation.submit(fields))}>
            {confirmation.askDuration && <SuspensionDurationField />}
          </AdminConfirmDialog>}
          {confirmingRestriction && detail.targetPreview && (
            <ModerationReasonDialog title={restrictionLabel} target={detail.targetPreview}
              onClose={() => setConfirmingRestriction(false)} onSubmit={restrict} />
          )}
        </>
      )}
    </div>
  )
}
