import { useEffect, useState } from 'react'
import { adminAuditApi, type AdminAuditEntry, type AdminAuditOutcome } from './api'
import { usePreferences } from '../../preferences'

const operationLabels: Record<string, string> = {
  'Admin.UpdateUserStatus': 'auditUpdateUser',
  'Admin.WarnUser': 'WarnUser',
  'Admin.SuspendUser': 'SuspendUser',
  'Admin.UnsuspendUser': 'UnsuspendUser',
  'Admin.DisableUser': 'DisableUser',
  'Admin.EnableUser': 'EnableUser',
  'Admin.UpdateReportStatus': 'auditUpdateReport',
  'Admin.DismissReport': 'DismissReport',
  'Admin.RemoveReportedContent': 'auditRemoveReportedContent',
  'Admin.WarnReportedUser': 'WarnUser',
  'Admin.SuspendReportedUser': 'SuspendUser',
  'Admin.RestrictReportedCommunity': 'auditRestrictCommunity',
  'Admin.DeletePost': 'RemovePost',
  'AdminCommunities.SetRestriction': 'auditCommunityRestriction',
  'AdminAds.UpdateSidebar': 'auditUpdateBanner',
  'AdminAds.ApproveProposal': 'auditApproveAd',
  'AdminAds.RejectProposal': 'auditRejectAd',
  'AdminAds.PublishProposal': 'auditPublishAd',
  'AdminAnnouncements.Publish': 'announcementAuditPublish',
  'Password.ChangePassword': 'changePassword',
  'TwoFactor.SetupTwoFactor': 'setUpTwoFactor',
  'TwoFactor.EnableTwoFactor': 'enableTwoFactor',
  'TwoFactor.DisableTwoFactor': 'disableTwoFactor',
  'TwoFactor.RegenerateRecoveryCodes': 'regenerateRecoveryCodes',
  'Sessions.RevokeSession': 'revokeSession',
  'Sessions.RevokeOtherSessions': 'revokeOtherSessions',
}

const targetLabels: Record<string, string> = {
  account: 'user', user: 'user', report: 'auditTargetReport', post: 'post',
  page: 'page', group: 'group', session: 'auditTargetSession',
  adProposal: 'auditTargetAdProposal', adBanner: 'auditTargetBanner',
  system: 'auditTargetSystem',
  announcement: 'announcementAuditTarget',
}
const outcomeLabels = { succeeded: 'auditSucceeded', failed: 'auditFailed', pending: 'auditPending' }
const outcomeColors = { succeeded: 'bg-secondary/15 text-secondary', failed: 'bg-danger/15 text-danger', pending: 'bg-warning/15 text-warning' }

interface AuditRequest {
  query: string
  outcome: AdminAuditOutcome | ''
  cursor?: string
}

export default function AdminAuditLog() {
  const { language, t } = usePreferences()
  const date = new Intl.DateTimeFormat(language, { dateStyle: 'short', timeStyle: 'medium' })
  const [query, setQuery] = useState('')
  const [outcome, setOutcome] = useState<AuditRequest['outcome']>('')
  const [request, setRequest] = useState<AuditRequest>({ query: '', outcome: '' })
  const [entries, setEntries] = useState<AdminAuditEntry[]>([])
  const [nextCursor, setNextCursor] = useState<string | null>(null)
  const [loading, setLoading] = useState(true)
  const [loadFailed, setLoadFailed] = useState(false)

  useEffect(() => {
    const controller = new AbortController()
    void adminAuditApi.list(request.query, request.outcome, request.cursor, controller.signal)
      .then((page) => {
        if (controller.signal.aborted) return
        setEntries((current) => request.cursor ? [...current, ...page.items] : page.items)
        setNextCursor(page.nextCursor)
      }).catch(() => {
        if (!controller.signal.aborted) setLoadFailed(true)
      }).finally(() => {
        if (!controller.signal.aborted) setLoading(false)
      })
    return () => controller.abort()
  }, [request])

  const load = (next: AuditRequest) => {
    setLoading(true)
    setLoadFailed(false)
    if (!next.cursor) {
      setEntries([])
      setNextCursor(null)
    }
    setRequest({ ...next })
  }

  return <section className="management-panel overflow-hidden" aria-label={t('auditLog')}>
    <form className="flex flex-wrap items-end gap-2 border-b border-border p-4" onSubmit={(event) => {
      event.preventDefault()
      load({ query: query.trim(), outcome })
    }}>
      <label className="grid min-w-0 flex-1 basis-52 gap-1 text-sm font-semibold">
        {t('auditSearch')}
        <input type="search" value={query} maxLength={120} onChange={(event) => setQuery(event.target.value)}
          placeholder={t('auditSearchHint')} className="min-w-0 rounded-lg border border-border bg-surface-2 px-3 py-2 font-normal" />
      </label>
      <label className="grid gap-1 text-sm font-semibold">
        {t('auditOutcome')}
        <select value={outcome} onChange={(event) => setOutcome(event.target.value as AuditRequest['outcome'])}
          className="rounded-lg border border-border bg-surface-2 px-3 py-2 font-normal">
          <option value="">{t('all')}</option>
          {Object.entries(outcomeLabels).map(([value, label]) => <option key={value} value={value}>{t(label)}</option>)}
        </select>
      </label>
      <button className="rounded-lg bg-primary px-3 py-2 text-sm font-semibold text-white">{t('search')}</button>
      <button type="button" disabled={loading} className="refresh-button"
        onClick={() => load({ query: request.query, outcome: request.outcome })}>{t('refresh')}</button>
    </form>

    {loadFailed && <div role="alert" className="flex flex-wrap items-center gap-2 px-4 py-3 text-sm text-danger">
      {t('auditLoadFailed')} <button type="button" className="font-semibold underline" onClick={() => load(request)}>{t('retry')}</button>
    </div>}

    {entries.length > 0 && <div className="overflow-x-auto">
      <table className="min-w-full text-left text-sm">
        <thead className="bg-surface-2 text-xs font-semibold text-text-muted">
          <tr>{['auditTime', 'administrator', 'auditAction', 'target', 'auditOutcome'].map((field) =>
            <th key={field} scope="col" className="px-4 py-3">{t(field)}</th>)}</tr>
        </thead>
        <tbody className="divide-y divide-border">
          {entries.map((entry) => {
            const state = entry.statusCode == null ? 'pending' : entry.statusCode >= 200 && entry.statusCode < 300 ? 'succeeded' : 'failed'
            const label = operationLabels[entry.operation]
            return <tr key={entry.id} className="align-top">
              <td className="whitespace-nowrap px-4 py-3"><time dateTime={entry.createdAtUtc}>{date.format(new Date(entry.createdAtUtc))}</time></td>
              <td className="px-4 py-3" title={entry.actorUserId}>
                {entry.actorUsername ? `@${entry.actorUsername}` : <code className="text-xs">{entry.actorUserId}</code>}
              </td>
              <td className="min-w-52 px-4 py-3">
                <p className="font-semibold">{label ? t(label) : entry.operation}</p>
                <details className="mt-1 text-xs text-text-muted">
                  <summary>{t('auditRequestDetails')}</summary>
                  <p className="mt-1 break-all font-mono">{entry.method} /{entry.route.replace(/^\//, '')}</p>
                  <p className="mt-1 break-all font-mono">{entry.requestId}</p>
                </details>
              </td>
              <td className="px-4 py-3">
                <p>{t(targetLabels[entry.targetType] ?? 'target')}</p>
                {entry.targetId && <code className="mt-1 block text-xs text-text-muted">{entry.targetId}</code>}
              </td>
              <td className="whitespace-nowrap px-4 py-3">
                <span className={`rounded px-2 py-1 text-xs font-semibold ${outcomeColors[state]}`}>
                  {t(outcomeLabels[state])}{entry.statusCode != null && ` · ${entry.statusCode}`}
                </span>
              </td>
            </tr>
          })}
        </tbody>
      </table>
    </div>}

    {loading && <p role="status" className="p-4 text-sm text-text-muted">{t('auditLoading')}</p>}
    {!loading && !loadFailed && entries.length === 0 && <p className="p-4 text-sm text-text-muted">{t('auditEmpty')}</p>}
    {nextCursor && !loading && !loadFailed && <div className="border-t border-border p-4">
      <button type="button" className="refresh-button" onClick={() => load({ ...request, cursor: nextCursor })}>{t('loadMore')}</button>
    </div>}
  </section>
}
