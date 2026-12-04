import { useEffect, useId, useRef } from 'react'
import { BellRing, CircleCheck, LoaderCircle, Send, X } from 'lucide-react'
import { usePreferences } from '../../preferences'
import type { AnnouncementContent, SystemAnnouncement } from './api'

export type AnnouncementDialogState =
  | { kind: 'preview'; content: AnnouncementContent }
  | { kind: 'history' | 'sent'; content: SystemAnnouncement }

interface Props {
  view: AnnouncementDialogState
  sending: boolean
  error: string | null
  onClose: () => void
  onSend: (content: AnnouncementContent) => void
}

export default function AnnouncementDialog({ view, sending, error, onClose, onSend }: Props) {
  const { language, t } = usePreferences()
  const dialog = useRef<HTMLDialogElement>(null)
  const closeAction = useRef<HTMLButtonElement>(null)
  const titleId = useId()
  const summaryId = useId()
  const isPreview = view.kind === 'preview'
  const isSent = view.kind === 'sent'
  const Icon = isSent ? CircleCheck : BellRing
  const heading = isPreview ? 'announcementPreview' : isSent ? 'announcementSentTitle' : 'announcementDetails'
  const sender = isPreview ? null : view.content.senderUsername ? `@${view.content.senderUsername}` : view.content.senderUserId
  const count = isPreview ? null : view.content.recipientCount.toLocaleString(language)
  const summary = isPreview ? t('announcementConfirm')
    : t(isSent ? 'announcementSent' : 'announcementRecipients').replace('{count}', count ?? '')

  useEffect(() => {
    const element = dialog.current
    element?.showModal()
    return () => element?.close()
  }, [])

  useEffect(() => {
    if (!sending) closeAction.current?.focus({ preventScroll: true })
  }, [view.kind, sending])

  function close() {
    if (sending) return
    dialog.current?.close()
    onClose()
  }

  return <dialog ref={dialog} aria-labelledby={titleId} aria-describedby={summaryId}
    onCancel={(event) => { event.preventDefault(); close() }}
    className="m-auto w-[calc(100%-2rem)] max-w-lg overflow-hidden rounded-2xl border border-border bg-surface text-text shadow-2xl backdrop:bg-black/60 backdrop:backdrop-blur-xs">
    <div className="flex max-h-[calc(100dvh-2.25rem)] flex-col">
      <header className="relative shrink-0 border-b border-border bg-linear-to-br from-primary/15 to-surface px-5 pb-5 pt-6 sm:px-6">
        <button type="button" aria-label={t('close')} disabled={sending} onClick={close}
          className="absolute right-4 top-4 grid size-9 place-items-center rounded-full text-text-muted hover:bg-surface-hover hover:text-text">
          <X size={19} aria-hidden="true" />
        </button>
        <span className={`mb-3 grid size-11 place-items-center rounded-xl ${isSent ? 'bg-secondary/15 text-secondary' : 'bg-primary/15 text-primary-light'}`}>
          <Icon size={22} aria-hidden="true" />
        </span>
        <h2 id={titleId} className="font-heading text-xl font-bold">{t(heading)}</h2>
        <p id={summaryId} className="mt-1 text-sm leading-6 text-text-muted" role={isSent ? 'status' : undefined}>{summary}</p>
      </header>

      <div className="min-h-0 overflow-y-auto overscroll-contain p-5 sm:p-6" tabIndex={0}>
        <div className="rounded-xl border border-border bg-surface-2 p-4 sm:p-5">
          <h3 className="font-heading text-base font-bold [overflow-wrap:anywhere]">{view.content.title}</h3>
          <p className="mt-2 whitespace-pre-wrap text-sm leading-6 [overflow-wrap:anywhere]">{view.content.body}</p>
          {!isPreview && <div className="mt-4 flex flex-wrap items-center gap-x-3 gap-y-1 border-t border-border pt-3 text-xs text-text-muted [overflow-wrap:anywhere]">
            <time dateTime={view.content.createdAtUtc}>
              {new Intl.DateTimeFormat(language, { dateStyle: 'medium', timeStyle: 'short' }).format(new Date(view.content.createdAtUtc))}
            </time>
            <span>{sender}</span>
          </div>}
        </div>
      </div>

      <footer className="flex shrink-0 flex-wrap justify-end gap-2 border-t border-border bg-surface px-5 py-4 sm:px-6">
        {isPreview && error && <p role="alert" className="w-full rounded-xl border border-danger/30 bg-danger/10 px-4 py-3 text-sm text-danger">{error}</p>}
        <button type="button" ref={closeAction} disabled={sending} onClick={close}
          className={`rounded-lg border px-4 py-2.5 text-sm font-semibold ${isPreview ? 'border-border bg-surface-2 hover:bg-surface-hover' : 'border-transparent bg-primary-dark text-white hover:brightness-110'}`}>
          {t(isPreview ? 'announcementBackToEdit' : 'close')}
        </button>
        {isPreview && <button type="button" disabled={sending} onClick={() => onSend(view.content)}
          className="inline-flex items-center justify-center gap-2 rounded-lg bg-primary-dark px-4 py-2.5 text-sm font-semibold text-white hover:brightness-110">
          {sending ? <LoaderCircle size={16} className="motion-safe:animate-spin" aria-hidden="true" /> : <Send size={16} aria-hidden="true" />}
          {t(sending ? 'announcementSending' : 'announcementSend')}
        </button>}
      </footer>
    </div>
  </dialog>
}
