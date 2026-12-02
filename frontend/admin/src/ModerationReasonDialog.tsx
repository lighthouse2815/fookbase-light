import { useEffect, useRef, useState } from 'react'
import { ApiError } from './api/client'
import { usePreferences } from './preferences'

interface Props {
  title: string
  target: string
  onClose: () => void
  onSubmit: (reason: string) => Promise<void>
}

export default function ModerationReasonDialog({ title, target, onClose, onSubmit }: Props) {
  const { t } = usePreferences()
  const dialog = useRef<HTMLDialogElement>(null)
  const [reason, setReason] = useState('')
  const [error, setError] = useState<string | null>(null)
  const [saving, setSaving] = useState(false)

  useEffect(() => { dialog.current?.showModal() }, [])

  const submit = async () => {
    if (!reason.trim() || saving) return
    setSaving(true)
    setError(null)
    try {
      await onSubmit(reason.trim())
      onClose()
    } catch (requestError) {
      setError(requestError instanceof ApiError ? requestError.message : t('unableUpdateCommunity'))
      setSaving(false)
    }
  }

  return (
    <dialog ref={dialog} aria-labelledby="restriction-title"
      onCancel={(event) => { event.preventDefault(); if (!saving) onClose() }}
      className="m-auto w-11/12 max-w-md rounded-xl border border-border bg-surface p-5 text-text backdrop:bg-black/60">
      <h2 id="restriction-title" className="font-heading text-lg font-bold">{title}</h2>
      <p className="mt-1 break-words text-sm text-text-muted">{target}</p>
      <form onSubmit={(event) => { event.preventDefault(); void submit() }} className="mt-4 grid gap-4">
        <label className="grid gap-2 text-sm font-semibold">
          {t('reason')}
          <textarea value={reason} onChange={(event) => setReason(event.target.value)} required rows={3}
            disabled={saving} maxLength={500} className="rounded-lg border border-border bg-surface-2 px-3 py-2 font-normal" />
        </label>
        {error && <p role="alert" className="text-sm text-danger">{error}</p>}
        <div className="flex flex-wrap justify-end gap-2">
          <button type="button" disabled={saving} onClick={onClose} className="refresh-button disabled:opacity-60">{t('cancel')}</button>
          <button disabled={saving || !reason.trim()} className="rounded-lg bg-primary px-3 py-2 text-sm font-semibold text-white disabled:opacity-60">
            {saving ? t('saving') : title}
          </button>
        </div>
      </form>
    </dialog>
  )
}
