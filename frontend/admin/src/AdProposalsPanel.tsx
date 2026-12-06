import { useEffect, useRef, useState, type FormEvent } from 'react'
import { ExternalLink, ImageIcon, PanelRight, RefreshCw } from 'lucide-react'
import { adminAdsApi, type AdProposalStatus } from './api/ads'
import { ApiError } from './api/client'
import { usePreferences } from './preferences'

type Decision = 'approve' | 'reject' | 'publish'

const statuses = ['pending', 'approved', 'rejected'] as const
const statusClass = {
  pending: 'bg-warning/10 text-warning',
  approved: 'bg-secondary/10 text-secondary',
  rejected: 'bg-danger/10 text-danger',
}
const actionClass = 'rounded-lg border border-border px-3 py-2 text-sm font-semibold hover:bg-surface-2 disabled:opacity-50'
const primaryClass = 'rounded-lg bg-primary-dark px-3 py-2 text-sm font-semibold text-white disabled:opacity-50'
const fieldClass = 'rounded-lg border border-border bg-surface-2 p-2 text-text'

export default function AdProposalsPanel() {
  const { language, t } = usePreferences()
  const [status, setStatus] = useState<AdProposalStatus | ''>('pending')
  const [offset, setOffset] = useState(0)
  const [revision, setRevision] = useState(0)
  const [page, setPage] = useState<Awaited<ReturnType<typeof adminAdsApi.list>> | null>(null)
  const [banner, setBanner] = useState<Awaited<ReturnType<typeof adminAdsApi.getSidebar>>>()
  const [loading, setLoading] = useState(true)
  const [loadError, setLoadError] = useState<string | null>(null)
  const [selectedId, setSelectedId] = useState<string | null>(null)
  const [image, setImage] = useState<{ contentVersion?: string; url?: string } | null>(null)
  const [previewRevision, setPreviewRevision] = useState(0)
  const [isRejecting, setIsRejecting] = useState(false)
  const [reason, setReason] = useState('')
  const [action, setAction] = useState<Decision | 'save-banner' | null>(null)
  const [actionError, setActionError] = useState<string | null>(null)
  const [editingBanner, setEditingBanner] = useState(false)
  const [bannerError, setBannerError] = useState<string | null>(null)
  const [notice, setNotice] = useState<string | null>(null)
  const actionInFlight = useRef(false)
  const dateFormat = new Intl.DateTimeFormat(language, { dateStyle: 'medium', timeStyle: 'short' })
  const selected = page?.items.find((proposal) => proposal.id === selectedId)
  const previewId = selected?.id
  const contentVersion = selected?.contentVersion
  const preview = image?.contentVersion === contentVersion ? image : null
  const imageError = preview !== null && !preview.url
  const isPublished = banner?.enabled && banner.sourceProposalId === selected?.id

  useEffect(() => {
    const request = new AbortController()
    const init = { signal: request.signal }
    void Promise.all([adminAdsApi.list(status, offset, init), adminAdsApi.getSidebar(init)])
      .then(([nextPage, nextBanner]) => {
        if (request.signal.aborted) return
        setPage(nextPage)
        setBanner(nextBanner)
      })
      .catch((error: unknown) => {
        if (!request.signal.aborted) setLoadError(error instanceof ApiError ? error.message : t('unableLoadAdProposals'))
      })
      .finally(() => { if (!request.signal.aborted) setLoading(false) })
    return () => request.abort()
  }, [status, offset, revision, t])

  useEffect(() => {
    if (!previewId) return
    const request = new AbortController()
    void adminAdsApi.getImage(previewId, contentVersion, { signal: request.signal })
      .then(({ url }) => { if (!request.signal.aborted) setImage({ contentVersion, url }) })
      .catch(() => { if (!request.signal.aborted) setImage({ contentVersion }) })
    return () => request.abort()
  }, [previewId, contentVersion, previewRevision])

  const reload = () => {
    setLoadError(null)
    setLoading(true)
    setRevision((current) => current + 1)
  }

  const selectProposal = (id: string | null) => {
    setSelectedId(id)
    setImage(null)
    setPreviewRevision((current) => current + 1)
    setIsRejecting(false)
    setReason('')
    setActionError(null)
  }

  const changePage = (nextOffset: number) => {
    selectProposal(null)
    setOffset(nextOffset)
    reload()
  }

  const decide = async (decision: Decision) => {
    if (!selected || actionInFlight.current) return
    if (decision === 'reject' && !reason.trim()) return
    actionInFlight.current = true
    setAction(decision)
    setActionError(null)
    setNotice(null)
    try {
      if (decision === 'publish') {
        setBanner(await adminAdsApi.publish(selected.id, selected.contentVersion))
        setNotice(t('adPublished'))
      } else {
        const reviewed = decision === 'approve'
          ? await adminAdsApi.approve(selected.id, selected.contentVersion)
          : await adminAdsApi.reject(selected.id, reason.trim(), selected.contentVersion)
        const belongsToFilter = !status || reviewed.status === status
        if (!belongsToFilter) {
          selectProposal(null)
          if (page?.items.length === 1 && offset > 0) setOffset(Math.max(0, offset - page.limit))
        }
        setIsRejecting(false)
        setNotice(t(decision === 'approve' ? 'adApproved' : 'adRejected'))
      }
      reload()
    } catch (error) {
      setActionError(error instanceof ApiError ? error.message : t('unableReviewAdProposal'))
    } finally {
      actionInFlight.current = false
      setAction(null)
    }
  }

  const reject = (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault()
    void decide('reject')
  }

  const saveBanner = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault()
    if (actionInFlight.current || loading || loadError) return
    const values = new FormData(event.currentTarget)
    actionInFlight.current = true
    setAction('save-banner')
    setBannerError(null)
    setNotice(null)
    try {
      const settings = await adminAdsApi.updateSidebar({
        userId: banner?.userId ?? null,
        sponsorName: String(values.get('sponsorName') ?? '').trim(),
        altText: String(values.get('altText') ?? '').trim(),
        mediaId: String(values.get('mediaId') ?? '').trim(),
        targetUrl: String(values.get('targetUrl') ?? '').trim(),
        enabled: values.has('enabled'),
      })
      setBanner(settings)
      setEditingBanner(false)
      setNotice(t('adBannerSaved'))
      reload()
    } catch (error) {
      setBannerError(error instanceof ApiError ? error.message : t('unableSaveAdBanner'))
    } finally {
      actionInFlight.current = false
      setAction(null)
    }
  }

  return (
    <section className="space-y-4" aria-label={t('ads')}>
      <div className="management-panel space-y-4 p-4 sm:p-5">
        <div className="flex flex-wrap items-center gap-3.5">
          <span className="grid h-11 w-11 shrink-0 place-items-center rounded-xl bg-primary/15 text-primary-light"><PanelRight size={21} aria-hidden="true" /></span>
          <div className="min-w-0 flex-1">
            <h2 className="font-heading text-sm font-bold">{t('currentAdBanner')}</h2>
            <p className="mt-0.5 text-sm text-text-muted [overflow-wrap:anywhere]">{banner?.enabled ? banner.sponsorName : t('noActiveAdBanner')}</p>
          </div>
          {!editingBanner && <button type="button" className={actionClass} disabled={loading || Boolean(loadError) || action !== null}
            onClick={() => { setBannerError(null); setEditingBanner(true) }}>{t('editAdBanner')}</button>}
        </div>
        {editingBanner && <form className="grid gap-3 border-t border-border pt-4" onSubmit={saveBanner} aria-busy={action === 'save-banner'}>
          <fieldset className="grid gap-3 sm:grid-cols-2" disabled={action !== null || loading}>
            <label className="grid gap-1 text-sm font-semibold">{t('adSponsorName')}<input name="sponsorName" required maxLength={120} defaultValue={banner?.sponsorName ?? ''} className={fieldClass} /></label>
            <label className="grid gap-1 text-sm font-semibold">{t('adImageDescription')}<input name="altText" required maxLength={240} defaultValue={banner?.altText ?? ''} className={fieldClass} /></label>
            <label className="grid gap-1 text-sm font-semibold">{t('adMediaId')}<input name="mediaId" required maxLength={36} defaultValue={banner?.mediaId ?? ''} className={fieldClass} /></label>
            <label className="grid gap-1 text-sm font-semibold">{t('adTargetUrl')}<input name="targetUrl" type="url" required maxLength={2048} defaultValue={banner?.targetUrl ?? ''} className={fieldClass} /></label>
            <label className="flex items-center gap-2 text-sm"><input name="enabled" type="checkbox" defaultChecked={banner?.enabled ?? true} />{t('adBannerEnabled')}</label>
          </fieldset>
          {bannerError && <p role="alert" className="text-sm text-danger">{bannerError}</p>}
          <div className="flex flex-wrap gap-2">
            <button type="submit" className={primaryClass} disabled={action !== null || loading || Boolean(loadError)}>{t(action === 'save-banner' ? 'saving' : 'saveAdBanner')}</button>
            <button type="button" className={actionClass} disabled={action === 'save-banner'} onClick={() => setEditingBanner(false)}>{t('cancel')}</button>
          </div>
        </form>}
      </div>
      {notice && <p role="status" className="rounded-lg border border-secondary/25 bg-secondary/10 p-3 text-sm text-secondary">{notice}</p>}
      <div className="ad-review-grid">
        <div className="management-panel min-w-0 overflow-hidden rounded-xl">
          <div className="flex flex-wrap items-center justify-between gap-3 border-b border-border p-4">
            <h2 className="font-heading text-base font-bold">{t('adProposalQueue')}</h2>
            <div className="flex flex-wrap gap-2">
              <select value={status} aria-label={t('adProposalStatus')} disabled={loading || action !== null}
                onChange={(event) => { setStatus(event.target.value as AdProposalStatus | ''); changePage(0) }}
                className="rounded-lg border border-border bg-bg px-3 py-2 text-sm text-text">
                <option value="">{t('all')}</option>
                {statuses.map((value) => <option key={value} value={value}>{t(`adStatus_${value}`)}</option>)}
              </select>
              <button type="button" className={`${actionClass} grid place-items-center`} aria-label={t('refresh')} title={t('refresh')}
                disabled={loading || action !== null} onClick={reload}><RefreshCw size={16} aria-hidden="true" /></button>
            </div>
          </div>
          {loading && <p role="status" className="p-4 text-sm text-text-muted">{t('loadingAdProposals')}</p>}
          {loadError && <p role="alert" className="p-4 text-sm text-danger">{loadError}</p>}
          {!loading && !loadError && page?.items.length === 0 && <div className="grid justify-items-center gap-3 px-5 py-10 text-center text-sm text-text-muted">
            <span className="grid h-10 w-10 place-items-center rounded-xl bg-surface-3"><ImageIcon size={19} aria-hidden="true" /></span>
            <p>{t('noAdProposals')}</p>
          </div>}
          {!loading && !loadError && page && <ul className="divide-y divide-border">
            {page.items.map((proposal) => (
              <li key={proposal.id}>
                <button type="button" aria-pressed={proposal.id === selected?.id} onClick={() => selectProposal(proposal.id)} disabled={action !== null}
                  className="ad-proposal-row flex w-full items-start justify-between gap-3 px-4 py-3.5 text-left hover:bg-surface-3">
                  <span className="min-w-0">
                    <span className="block font-semibold [overflow-wrap:anywhere]">{proposal.sponsorName}</span>
                    <time dateTime={proposal.createdAtUtc} className="mt-1 block text-xs text-text-muted">{dateFormat.format(new Date(proposal.createdAtUtc))}</time>
                  </span>
                  <span className={`shrink-0 rounded-full px-2 py-1 text-xs font-semibold ${statusClass[proposal.status]}`}>{t(`adStatus_${proposal.status}`)}</span>
                </button>
              </li>
            ))}
          </ul>}
          {page && (offset > 0 || offset + page.limit < page.total) && <div className="flex justify-between gap-3 border-t border-border p-4">
            <button type="button" className={actionClass} disabled={loading || action !== null || offset === 0}
              onClick={() => changePage(Math.max(0, offset - page.limit))}>{t('adPreviousPage')}</button>
            <button type="button" className={actionClass} disabled={loading || action !== null || offset + page.limit >= page.total}
              onClick={() => changePage(offset + page.limit)}>{t('adNextPage')}</button>
          </div>}
        </div>

        {!selected && !loading && !loadError && Boolean(page?.items.length) && <div className="management-panel hidden p-5 min-[1080px]:block">
          <div className="ad-preview-stage">
            <div className="grid justify-items-center gap-3 text-center text-sm text-text-muted">
              <ImageIcon size={23} aria-hidden="true" /><p>{t('selectAdProposal')}</p>
            </div>
          </div>
        </div>}
        {selected && <div className="management-panel min-w-0 space-y-4 p-4 sm:p-5">
          <div>
            <h2 className="font-heading text-lg font-bold [overflow-wrap:anywhere]">{selected.sponsorName}</h2>
            {isPublished && <p className="mt-1 text-sm text-secondary">{t('adCurrentlyPublished')}</p>}
          </div>
          <div className="ad-preview-stage">
            {imageError ? <div className="flex flex-wrap items-center justify-center gap-3 text-sm">
              <p role="alert" className="text-danger">{t('unableLoadAdImage')}</p>
              <button type="button" className={actionClass} disabled={loading}
                onClick={() => { selectProposal(selected.id); reload() }}>{t('retry')}</button>
            </div> : preview?.url ? <img src={preview.url} alt={selected.altText} onError={() => setImage({ contentVersion })}
              className="aspect-[6/5] w-full max-w-[320px] rounded-lg object-contain" />
              : <p role="status" className="text-sm text-text-muted">{t('loadingAdImage')}</p>}
          </div>
          <p className="text-sm text-text-muted [overflow-wrap:anywhere]">{selected.altText}</p>
          <a href={selected.targetUrl} target="_blank" rel="noopener noreferrer sponsored" className="flex items-start gap-2 rounded-lg border border-border bg-bg p-3 text-sm text-primary-light hover:underline">
            <ExternalLink size={15} className="mt-0.5 shrink-0" aria-hidden="true" />
            <span className="min-w-0 [overflow-wrap:anywhere]">{selected.targetUrl}</span>
          </a>
          {selected.rejectionReason && <p className="rounded-lg bg-danger/10 p-3 text-sm text-danger [overflow-wrap:anywhere]">
            <strong>{t('adRejectionReason')}</strong> {selected.rejectionReason}
          </p>}
          {actionError && <p role="alert" className="text-sm text-danger">{actionError}</p>}
          {selected.status === 'pending' && (isRejecting ? (
            <form className="space-y-3" onSubmit={reject}>
              <label className="grid gap-2 text-sm font-semibold">{t('adRejectionReason')}
                <textarea required maxLength={500} rows={3} value={reason} onChange={(event) => setReason(event.target.value)}
                  className="rounded-lg border border-border bg-surface-2 p-2 text-text" disabled={action !== null} />
              </label>
              <div className="flex flex-wrap gap-2">
                <button type="submit" className={actionClass} disabled={!reason.trim() || action !== null || loading}>{t('rejectAd')}</button>
                <button type="button" className={actionClass} onClick={() => setIsRejecting(false)} disabled={action !== null}>{t('close')}</button>
              </div>
            </form>
          ) : <div className="flex flex-wrap gap-2">
            <button type="button" className={primaryClass} disabled={!preview?.url || action !== null || loading}
              onClick={() => void decide('approve')}>{t('approveAd')}</button>
            <button type="button" className={actionClass} disabled={action !== null || loading} onClick={() => setIsRejecting(true)}>{t('rejectAd')}</button>
          </div>)}
          {selected.status === 'approved' && !isPublished && <button type="button" className={primaryClass}
            disabled={editingBanner || action !== null || loading} onClick={() => void decide('publish')}>
            {t(banner?.enabled ? 'replaceAdBanner' : 'publishAdBanner')}
          </button>}
        </div>}
      </div>
    </section>
  )
}
