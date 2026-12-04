import type { AppNotification } from '../../api/notifications'
import { usePreferences } from '../../preferences'
import AppDialog from './AppDialog'
import NotificationAvatar from './NotificationAvatar'

export default function SystemAnnouncementDialog({ notification, onClose }: {
  notification: AppNotification
  onClose: () => void
}) {
  const { language, t } = usePreferences()
  const { announcement } = notification
  if (!announcement) return null

  const time = new Intl.DateTimeFormat(language, { dateStyle: 'long', timeStyle: 'short' })
    .format(new Date(notification.createdAtUtc))

  return <AppDialog title={announcement.title} onClose={onClose}
    className="max-w-lg [&>h2]:pr-9 [&>h2]:leading-tight [&>h2]:[overflow-wrap:anywhere]">
    <button type="button" aria-label={t('close')} onClick={onClose}
      className="notification-focus absolute right-4 top-4 grid size-9 place-items-center rounded-full bg-surface-2 text-xl leading-none text-text-muted hover:bg-surface-hover hover:text-text">
      <span aria-hidden="true">×</span>
    </button>
    <div className="mt-4 flex items-center gap-3 border-b border-border pb-4">
      <NotificationAvatar notification={notification} compact />
      <div className="min-w-0">
        <p className="text-sm font-semibold text-primary">{t('systemAnnouncement')}</p>
        <time className="block text-xs text-text-muted" dateTime={notification.createdAtUtc}>{time}</time>
      </div>
    </div>
    <p className="my-4 whitespace-pre-wrap rounded-xl bg-surface-2 p-4 text-sm leading-7 text-text [overflow-wrap:anywhere]">
      {announcement.body}
    </p>
    <div className="sticky -bottom-5 -mx-5 flex justify-end border-t border-border bg-surface px-5 py-3">
      <button type="button" onClick={onClose} className="notification-focus rounded-lg bg-primary px-4 py-2 text-sm font-semibold text-white hover:brightness-110">
        {t('close')}
      </button>
    </div>
  </AppDialog>
}
