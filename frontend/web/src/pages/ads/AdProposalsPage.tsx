import { useQuery, useQueryClient } from '@tanstack/react-query'
import { useEffect, useRef, useState, type FormEvent } from 'react'
import { adsApi } from '../../api/ads'
import { ApiError } from '../../api/client'
import { mediaApi } from '../../api/media'
import { usePreferences } from '../../preferences'

const proposalQueryKey = ['ads', 'proposals', 'mine']
const imageTypes = ['image/jpeg', 'image/png', 'image/webp']
const inputClass = 'w-full rounded-lg border border-border bg-surface-2 px-3 py-2 text-text focus-visible:outline-2 focus-visible:outline-primary'
const pageButtonClass = 'rounded-lg border border-border px-3 py-2 text-sm font-medium hover:bg-surface-2 disabled:opacity-50'
const statusClass = {
  pending: 'bg-warning/10 text-warning',
  approved: 'bg-secondary/10 text-secondary',
  rejected: 'bg-danger/10 text-danger',
}

export default function AdProposalsPage() {
  const { language, t } = usePreferences()
  const queryClient = useQueryClient()
  const [offset, setOffset] = useState(0)
  const [image, setImage] = useState<{ file: File; previewUrl: string; mediaId?: string } | null>(null)
  const [isSubmitting, setIsSubmitting] = useState(false)
  const [progress, setProgress] = useState<number | null>(null)
  const [submissionError, setSubmissionError] = useState<string | null>(null)
  const [submitted, setSubmitted] = useState(false)
  const submitting = useRef(false)
  const { data, error, isPending, isFetching, refetch } = useQuery({
    queryKey: [...proposalQueryKey, offset],
    queryFn: ({ signal }) => adsApi.listMine(offset, { signal }),
  })
  const previewUrl = image?.previewUrl
  useEffect(() => () => { if (previewUrl) URL.revokeObjectURL(previewUrl) }, [previewUrl])

  const chooseImage = (file: File | undefined) => {
    setSubmitted(false)
    if (file && !imageTypes.includes(file.type)) {
      setImage(null)
      setSubmissionError(t('adImageFormats'))
      return
    }

    setSubmissionError(null)
    setImage(file ? { file, previewUrl: URL.createObjectURL(file) } : null)
  }

  const submit = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault()
    if (submitting.current) return
    const form = event.currentTarget
    setSubmitted(false)
    setSubmissionError(null)
    if (!image) {
      setSubmissionError(t('adImageFormats'))
      return
    }

    const values = new FormData(form)
    const sponsorName = String(values.get('sponsorName') ?? '').trim()
    const altText = String(values.get('altText') ?? '').trim()
    const targetUrl = String(values.get('targetUrl') ?? '').trim()
    if (!sponsorName || !altText || !URL.canParse(targetUrl) || new URL(targetUrl).protocol !== 'https:') {
      setSubmissionError(t('adProposalInvalid'))
      return
    }

    submitting.current = true
    setIsSubmitting(true)
    try {
      const mediaId = image.mediaId ?? await mediaApi.uploadFile(image.file, setProgress)
      setImage({ ...image, mediaId })
      setProgress(null)
      await adsApi.submitProposal({ sponsorName, altText, targetUrl, mediaId })
      form.reset()
      setImage(null)
      setSubmitted(true)
      setOffset(0)
      void queryClient.invalidateQueries({ queryKey: proposalQueryKey })
    } catch (failure) {
      setSubmissionError(failure instanceof ApiError ? failure.message : t('unableSubmitAdProposal'))
    } finally {
      submitting.current = false
      setIsSubmitting(false)
      setProgress(null)
    }
  }

  const dateFormat = new Intl.DateTimeFormat(language, { dateStyle: 'medium', timeStyle: 'short' })
  return (
    <div className="mx-auto max-w-5xl px-4 py-6 sm:px-6 sm:py-8">
      <h1 className="mb-5 text-2xl font-bold text-text sm:text-3xl">{t('adProposals')}</h1>
      <div className="grid items-start gap-5 lg:grid-cols-[minmax(0,1fr)_minmax(0,1fr)]">
        <section className="rounded-xl border border-border bg-surface p-4 sm:p-5" aria-labelledby="ad-submit-title">
          <h2 id="ad-submit-title" className="mb-4 text-lg font-bold text-text">{t('newAdProposal')}</h2>
          <form onSubmit={(event) => void submit(event)}>
            <fieldset disabled={isSubmitting} className="grid min-w-0 gap-4">
              <label className="grid gap-1.5 text-sm font-medium">{t('adSponsorName')}
                <input name="sponsorName" className={inputClass} required maxLength={120} />
              </label>
              <label className="grid gap-1.5 text-sm font-medium">{t('adImage')}
                <input type="file" accept={imageTypes.join(',')} className={inputClass} required
                  onChange={(event) => chooseImage(event.target.files?.[0])} />
                <span className="text-xs font-normal text-text-muted">{t('adImageFormats')}</span>
              </label>
              {previewUrl && <img src={previewUrl} alt={t('adImagePreview')} className="aspect-[6/5] w-44 rounded-lg border border-border bg-surface-2 object-contain" />}
              <label className="grid gap-1.5 text-sm font-medium">{t('adImageDescription')}
                <textarea name="altText" className={inputClass} required maxLength={240} rows={2} />
              </label>
              <label className="grid gap-1.5 text-sm font-medium">{t('adTargetUrl')}
                <input name="targetUrl" type="url" className={inputClass} placeholder="https://" required maxLength={2048} />
              </label>
              <button type="submit" className="rounded-lg bg-primary px-4 py-2.5 text-sm font-semibold text-white hover:bg-primary-dark disabled:opacity-60">
                {isSubmitting ? t('pleaseWait') : t('submitAdProposal')}
              </button>
            </fieldset>
            {progress !== null && <p role="status" className="mt-3 text-sm text-text-muted">{t('uploading')} {progress}%</p>}
            {submissionError && <p role="alert" className="mt-3 text-sm text-danger">{submissionError}</p>}
            {submitted && <p role="status" className="mt-3 text-sm text-secondary">{t('adProposalSubmitted')}</p>}
          </form>
        </section>

        <section className="min-w-0 rounded-xl border border-border bg-surface p-4 sm:p-5" aria-labelledby="ad-history-title">
          <h2 id="ad-history-title" className="mb-4 text-lg font-bold text-text">{t('myAdProposals')}</h2>
          {isPending && <p role="status" className="text-sm text-text-muted">{t('loading')}</p>}
          {error && <div className="flex flex-wrap items-center gap-3 text-sm">
            <p role="alert" className="text-danger">{error instanceof ApiError ? error.message : t('unableLoadAdProposals')}</p>
            <button type="button" onClick={() => void refetch()} className={pageButtonClass}>{t('retry')}</button>
          </div>}
          {data && data.total === 0 && <p className="text-sm text-text-muted">{t('noAdProposals')}</p>}
          {data && <ul className="divide-y divide-border">
            {data.items.map((proposal) => (
              <li key={proposal.id} className="space-y-2 py-3 first:pt-0">
                <div className="flex flex-wrap items-center justify-between gap-2">
                  <h3 className="min-w-0 font-semibold [overflow-wrap:anywhere]">{proposal.sponsorName}</h3>
                  <span className={`rounded-full px-2 py-1 text-xs font-semibold ${statusClass[proposal.status]}`}>{t(`adStatus_${proposal.status}`)}</span>
                </div>
                <p className="text-sm text-text-muted [overflow-wrap:anywhere]">{proposal.altText}</p>
                <time dateTime={proposal.createdAtUtc} className="text-xs text-text-muted">{dateFormat.format(new Date(proposal.createdAtUtc))}</time>
                {proposal.rejectionReason && <p className="rounded-lg bg-danger/10 p-2 text-sm text-danger [overflow-wrap:anywhere]">
                  <strong>{t('adRejectionReason')}</strong> {proposal.rejectionReason}
                </p>}
              </li>
            ))}
          </ul>}
          {data && (offset > 0 || offset + data.limit < data.total) && <div className="mt-3 flex justify-between gap-3 border-t border-border pt-3">
            <button type="button" className={pageButtonClass} disabled={offset === 0 || isFetching}
              onClick={() => setOffset(Math.max(0, offset - data.limit))}>{t('adPreviousPage')}</button>
            <button type="button" className={pageButtonClass} disabled={offset + data.limit >= data.total || isFetching}
              onClick={() => setOffset(offset + data.limit)}>{t('adNextPage')}</button>
          </div>}
        </section>
      </div>
    </div>
  )
}
