import { useEffect, useRef, useState, type FormEvent } from 'react'
import { BellRing, ChevronRight, Eye, History, LoaderCircle, PencilLine, RefreshCw, Users } from 'lucide-react'
import { ApiError } from '../../api/client'
import { usePreferences } from '../../preferences'
import AnnouncementDialog, { type AnnouncementDialogState } from './AnnouncementDialog'
import { announcementsApi, type AnnouncementContent, type SystemAnnouncement } from './api'

const titleLimit = 120
const bodyLimit = 2000
const fieldClass = 'w-full min-w-0 rounded-xl border border-border bg-surface-2 px-3.5 py-3 text-sm font-normal leading-6 text-text placeholder:text-text-light focus:border-primary-light focus:bg-surface'

export default function AnnouncementsPanel() {
  const { language, t } = usePreferences()
  const [title, setTitle] = useState('')
  const [body, setBody] = useState('')
  const [sending, setSending] = useState(false)
  const [dialog, setDialog] = useState<AnnouncementDialogState | null>(null)
  const [sendError, setSendError] = useState<string | null>(null)
  const draft = useRef<(AnnouncementContent & { id: string }) | null>(null)
  const titleInput = useRef<HTMLInputElement>(null)
  const [items, setItems] = useState<SystemAnnouncement[]>([])
  const [nextCursor, setNextCursor] = useState<string | null>(null)
  const [request, setRequest] = useState<{ cursor?: string }>({})
  const [loading, setLoading] = useState(true)
  const [loadFailed, setLoadFailed] = useState(false)
  const date = new Intl.DateTimeFormat(language, { dateStyle: 'medium', timeStyle: 'short' })

  useEffect(() => {
    const controller = new AbortController()
    void announcementsApi.list(request.cursor, controller.signal).then((page) => {
      if (controller.signal.aborted) return
      setItems((current) => request.cursor ? [...current, ...page.items] : page.items)
      setNextCursor(page.nextCursor)
    }).catch(() => {
      if (!controller.signal.aborted) setLoadFailed(true)
    }).finally(() => {
      if (!controller.signal.aborted) setLoading(false)
    })
    return () => controller.abort()
  }, [request])

  function load(cursor?: string) {
    setLoading(true)
    setLoadFailed(false)
    setRequest({ cursor })
  }

  function preview(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    const content = { title: title.trim(), body: body.trim() }
    if (sending || !content.title || !content.body) return
    setDialog({ kind: 'preview', content })
  }

  async function publish(content: AnnouncementContent) {
    if (sending) return
    const previous = draft.current
    const id = previous?.title === content.title && previous.body === content.body ? previous.id : crypto.randomUUID()
    draft.current = { id, ...content }
    setSending(true)
    setSendError(null)
    try {
      const announcement = await announcementsApi.publish(id, content)
      draft.current = null
      setTitle('')
      setBody('')
      setDialog({ kind: 'sent', content: announcement })
      load()
    } catch (error) {
      setSendError(error instanceof ApiError && error.status >= 400 && error.status < 500
        ? error.message
        : t('announcementSendFailed'))
    } finally {
      setSending(false)
    }
  }

  function closeDialog() {
    if (dialog?.kind === 'sent') titleInput.current?.focus({ preventScroll: true })
    setDialog(null)
  }

  return <div className="grid items-start gap-5 xl:grid-cols-[minmax(0,1.15fr)_minmax(0,1fr)]">
    <form className="management-panel min-w-0" onSubmit={preview} aria-labelledby="announcement-compose">
      <div className="flex items-center gap-3 rounded-t-[15px] border-b border-border bg-linear-to-br from-primary/10 to-surface p-4 sm:px-6 sm:py-5">
        <span className="grid size-10 shrink-0 place-items-center rounded-xl bg-primary/15 text-primary-light"><PencilLine size={19} aria-hidden="true" /></span>
        <h2 id="announcement-compose" className="font-heading text-base font-bold sm:text-lg">{t('announcementCompose')}</h2>
      </div>
      <div className="grid gap-5 p-4 sm:p-6">
        <label className="grid gap-2 text-sm font-semibold">
          <span className="flex justify-between gap-3">
            {t('announcementTitle')}
            <span aria-hidden="true" className="text-xs font-normal tabular-nums text-text-muted">{title.length}/{titleLimit}</span>
          </span>
          <input ref={titleInput} required maxLength={titleLimit} value={title} disabled={sending}
            placeholder={t('announcementTitleHint')} onChange={(event) => { setTitle(event.target.value); setSendError(null) }}
            className={fieldClass} />
        </label>
        <label className="grid gap-2 text-sm font-semibold">
          <span className="flex justify-between gap-3">
            {t('announcementBody')}
            <span aria-hidden="true" className="text-xs font-normal tabular-nums text-text-muted">{body.length}/{bodyLimit}</span>
          </span>
          <textarea required maxLength={bodyLimit} rows={7} value={body} disabled={sending}
            placeholder={t('announcementBodyHint')} onChange={(event) => { setBody(event.target.value); setSendError(null) }}
            className={`${fieldClass} resize-y`} />
        </label>
      </div>
      <div className="flex flex-wrap items-center justify-between gap-x-4 gap-y-3 border-t border-border px-4 py-4 sm:px-6">
        <span className="inline-flex items-center gap-2 text-xs font-medium text-text-muted">
          <Users size={16} className="shrink-0 text-primary-light" aria-hidden="true" />
          {t('announcementAudience')}
        </span>
        <button type="submit" disabled={sending || !title.trim() || !body.trim()} aria-haspopup="dialog"
          className="inline-flex items-center gap-2 rounded-lg bg-primary-dark px-4 py-2.5 text-sm font-semibold text-white hover:brightness-110 disabled:cursor-not-allowed">
          <Eye size={17} aria-hidden="true" />{t('announcementPreview')}
        </button>
      </div>
    </form>

    <section className="management-panel min-w-0 overflow-hidden" aria-labelledby="announcement-history" aria-busy={loading}>
      <div className="flex flex-wrap items-center justify-between gap-3 border-b border-border p-4 sm:px-5 sm:py-5">
        <h2 id="announcement-history" className="flex items-center gap-2.5 font-heading text-base font-bold sm:text-lg">
          <History size={20} className="text-primary-light" aria-hidden="true" />{t('announcementHistory')}
        </h2>
        <button type="button" disabled={loading} onClick={() => load()}
          className="inline-flex items-center gap-2 rounded-lg border border-border px-3 py-2 text-xs font-semibold text-text-muted hover:bg-surface-hover hover:text-text">
          <RefreshCw size={14} aria-hidden="true" />{t('refresh')}
        </button>
      </div>
      {items.length > 0 && <ul className="divide-y divide-border">
        {items.map((item) => <li key={item.id}>
          <button type="button" aria-haspopup="dialog" onClick={() => setDialog({ kind: 'history', content: item })}
            className="flex w-full items-start gap-3 px-4 py-4 text-left hover:bg-surface-2 focus-visible:-outline-offset-2 sm:px-5">
            <span className="grid size-9 shrink-0 place-items-center rounded-xl bg-primary/10 text-primary-light">
              <BellRing size={17} aria-hidden="true" />
            </span>
            <span className="min-w-0 flex-1">
              <span className="block font-semibold [overflow-wrap:anywhere]">{item.title}</span>
              <span className="mt-1 line-clamp-2 text-sm leading-5 text-text-muted [overflow-wrap:anywhere]">{item.body}</span>
              <span className="mt-2.5 flex flex-wrap items-center gap-x-3 gap-y-1 text-xs text-text-muted">
                <time dateTime={item.createdAtUtc}>{date.format(new Date(item.createdAtUtc))}</time>
                <span className="inline-flex items-center gap-1.5 rounded-full bg-primary/10 px-2 py-1 font-medium text-primary-light">
                  <Users size={13} aria-hidden="true" />
                  {t('announcementRecipients').replace('{count}', item.recipientCount.toLocaleString(language))}
                </span>
              </span>
            </span>
            <ChevronRight size={17} className="mt-2 shrink-0 text-text-muted" aria-hidden="true" />
          </button>
        </li>)}
      </ul>}
      {loading && <p role="status" className="flex items-center gap-2 p-5 text-sm text-text-muted">
        <LoaderCircle size={16} className="motion-safe:animate-spin" aria-hidden="true" />{t('announcementLoading')}
      </p>}
      {loadFailed && <p role="alert" className="p-4 text-sm text-danger">
        {t('announcementLoadFailed')} <button type="button" className="font-semibold underline"
          onClick={() => load(request.cursor)}>{t('retry')}</button>
      </p>}
      {!loading && !loadFailed && !items.length && <div className="grid justify-items-center gap-3 px-5 py-10 text-center">
        <span className="grid size-12 place-items-center rounded-2xl bg-surface-2 text-text-muted"><History size={22} aria-hidden="true" /></span>
        <p className="text-sm text-text-muted">{t('announcementEmpty')}</p>
      </div>}
      {nextCursor && !loading && !loadFailed && <div className="border-t border-border p-4">
        <button type="button" className="refresh-button" onClick={() => load(nextCursor)}>{t('loadMore')}</button>
      </div>}
    </section>
    {dialog && <AnnouncementDialog view={dialog} sending={sending} error={sendError} onClose={closeDialog}
      onSend={(content) => void publish(content)} />}
  </div>
}
