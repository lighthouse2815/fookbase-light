import { useEffect, useId, useRef, type ReactNode } from 'react'
import { LoaderCircle, ShieldAlert, X, type LucideIcon } from 'lucide-react'
import { usePreferences } from './preferences'

const iconTones = {
  danger: 'bg-danger/15 text-danger',
  warning: 'bg-warning/15 text-warning',
  success: 'bg-secondary/15 text-secondary',
}

interface Props {
  title: string
  description: string
  icon?: LucideIcon
  tone?: keyof typeof iconTones
  target?: ReactNode
  children?: ReactNode
  saving: boolean
  error: string | null
  onClose: () => void
  onConfirm: (fields: FormData) => void
}

export default function AdminConfirmDialog({ title, description, icon: Icon = ShieldAlert, tone = 'warning',
  target, children, saving, error, onClose, onConfirm }: Props) {
  const { t } = usePreferences()
  const dialog = useRef<HTMLDialogElement>(null)
  const cancelButton = useRef<HTMLButtonElement>(null)
  const titleId = useId()
  const descriptionId = useId()
  const targetId = useId()

  useEffect(() => {
    const element = dialog.current
    element?.showModal()
    cancelButton.current?.focus({ preventScroll: true })
    return () => element?.close()
  }, [])

  function close() {
    if (saving) return
    dialog.current?.close()
    onClose()
  }

  return (
    <dialog ref={dialog} aria-labelledby={titleId} aria-describedby={target ? `${descriptionId} ${targetId}` : descriptionId}
      onCancel={(event) => { event.preventDefault(); close() }}
      className="m-auto max-h-[calc(100dvh-2rem)] w-[calc(100%-2rem)] max-w-md overflow-y-auto overscroll-contain rounded-2xl border border-border bg-surface text-text shadow-2xl backdrop:bg-black/60 backdrop:backdrop-blur-xs">
      <header className="relative bg-linear-to-br from-primary/15 to-surface px-5 pb-5 pt-6 sm:px-6">
        <button type="button" aria-label={t('close')} disabled={saving} onClick={close}
          className="absolute right-4 top-4 grid size-9 place-items-center rounded-full text-text-muted hover:bg-surface-hover hover:text-text">
          <X size={19} aria-hidden="true" />
        </button>
        <span className={`mb-3 grid size-11 place-items-center rounded-xl ${iconTones[tone]}`}>
          <Icon size={22} aria-hidden="true" />
        </span>
        <h2 id={titleId} className="font-heading text-xl font-bold">{title}</h2>
        <p id={descriptionId} className="mt-1 text-sm leading-6 text-text-muted">{description}</p>
      </header>

      <form onSubmit={(event) => {
        event.preventDefault()
        if (!saving) onConfirm(new FormData(event.currentTarget))
      }}>
        {(target || children || error) && <fieldset disabled={saving} className="grid min-w-0 gap-4 border-t border-border p-5 sm:px-6">
          {target && <div id={targetId} className="rounded-xl border border-border bg-surface-2 p-3 text-sm [overflow-wrap:anywhere]">{target}</div>}
          {children}
          {error && <p role="alert" className="rounded-xl border border-danger/30 bg-danger/10 px-4 py-3 text-sm text-danger">{error}</p>}
        </fieldset>}

        <footer className="flex flex-wrap justify-end gap-2 border-t border-border px-5 py-4 sm:px-6">
          <button ref={cancelButton} type="button" disabled={saving} onClick={close}
            className="rounded-lg border border-border bg-surface-2 px-4 py-2.5 text-sm font-semibold hover:bg-surface-hover">
            {t('cancel')}
          </button>
          <button type="submit" disabled={saving}
            className={`inline-flex items-center justify-center gap-2 rounded-lg px-4 py-2.5 text-sm font-semibold hover:brightness-110 ${tone === 'danger' ? 'bg-danger text-neutral-950' : 'bg-primary-dark text-white'}`}>
            {saving && <LoaderCircle size={16} className="motion-safe:animate-spin" aria-hidden="true" />}
            {saving ? t('saving') : title}
          </button>
        </footer>
      </form>
    </dialog>
  )
}
