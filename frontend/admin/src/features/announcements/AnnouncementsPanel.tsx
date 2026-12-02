import { useEffect, useRef, useState, type FormEvent } from 'react'
import { ApiError } from '../../api/client'
import { usePreferences } from '../../preferences'
import { announcementsApi, type AnnouncementContent, type SystemAnnouncement } from './api'

export default function AnnouncementsPanel() {
  const { language, t } = usePreferences()
  const [title, setTitle] = useState('')
  const [body, setBody] = useState('')
  const [sending, setSending] = useState(false)
  const [sent, setSent] = useState<SystemAnnouncement | null>(null)
  const [sendError, setSendError] = useState<string | null>(null)
  const draft = useRef<(AnnouncementContent & { id: string }) | null>(null)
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

  async function publish(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    const content = { title: title.trim(), body: body.trim() }
    if (sending || !content.title || !content.body || !window.confirm(t('announcementConfirm'))) return

    const previous = draft.current
    const id = previous?.title === content.title && previous.body === content.body ? previous.id : crypto.randomUUID()
    draft.current = { id, ...content }
    setSending(true)
    setSent(null)
    setSendError(null)
    try {
      const announcement = await announcementsApi.publish(id, content)
      draft.current = null
      setTitle('')
      setBody('')
      setSent(announcement)
      load()
    } catch (error) {
      setSendError(error instanceof ApiError && error.status >= 400 && error.status < 500
        ? error.message
        : t('announcementSendFailed'))
    } finally {
      setSending(false)
    }
  }

  return <div className="grid items-start gap-5 xl:grid-cols-[minmax(0,2fr)_minmax(0,3fr)]">
    <form className="management-panel space-y-4 p-5" onSubmit={(event) => void publish(event)}>
      <label className="grid gap-1.5 text-sm font-semibold">
        {t('announcementTitle')}
        <input required maxLength={120} value={title} disabled={sending}
          onChange={(event) => setTitle(event.target.value)}
          className="rounded-lg border border-border bg-surface-2 px-3 py-2 font-normal" />
      </label>
      <label className="grid gap-1.5 text-sm font-semibold">
        {t('announcementBody')}
        <textarea required maxLength={2000} rows={7} value={body} disabled={sending}
          onChange={(event) => setBody(event.target.value)}
          className="resize-y rounded-lg border border-border bg-surface-2 px-3 py-2 font-normal" />
      </label>
      <button disabled={sending || !title.trim() || !body.trim()}
        className="rounded-lg bg-primary px-4 py-2 text-sm font-semibold text-white disabled:opacity-60">
        {t(sending ? 'announcementSending' : 'announcementSend')}
      </button>
      {sent && <p role="status" className="text-sm text-secondary">
        {t('announcementSent').replace('{count}', sent.recipientCount.toLocaleString(language))}
      </p>}
      {sendError && <p role="alert" className="text-sm text-danger">{sendError}</p>}
    </form>

    <section className="management-panel overflow-hidden" aria-labelledby="announcement-history">
      <div className="flex flex-wrap items-center justify-between gap-3 border-b border-border p-4">
        <h2 id="announcement-history" className="font-heading text-lg font-bold">{t('announcementHistory')}</h2>
        <button type="button" className="refresh-button" disabled={loading} onClick={() => load()}>{t('refresh')}</button>
      </div>
      <ul className="divide-y divide-border">
        {items.map((item) => <li key={item.id} className="space-y-2 p-4">
          <div className="flex flex-wrap gap-x-3 gap-y-1 text-xs text-text-muted">
            <time dateTime={item.createdAtUtc}>{date.format(new Date(item.createdAtUtc))}</time>
            <span>{item.senderUsername ? `@${item.senderUsername}` : item.senderUserId}</span>
            <span>{t('announcementRecipients').replace('{count}', item.recipientCount.toLocaleString(language))}</span>
          </div>
          <h3 className="font-semibold [overflow-wrap:anywhere]">{item.title}</h3>
          <p className="whitespace-pre-wrap text-sm text-text-muted [overflow-wrap:anywhere]">{item.body}</p>
        </li>)}
      </ul>
      {loading && <p role="status" className="p-4 text-sm text-text-muted">{t('announcementLoading')}</p>}
      {loadFailed && <p role="alert" className="p-4 text-sm text-danger">
        {t('announcementLoadFailed')} <button type="button" className="font-semibold underline"
          onClick={() => load(request.cursor)}>{t('retry')}</button>
      </p>}
      {!loading && !loadFailed && !items.length && <p className="p-4 text-sm text-text-muted">{t('announcementEmpty')}</p>}
      {nextCursor && !loading && !loadFailed && <div className="border-t border-border p-4">
        <button type="button" className="refresh-button" onClick={() => load(nextCursor)}>{t('loadMore')}</button>
      </div>}
    </section>
  </div>
}
