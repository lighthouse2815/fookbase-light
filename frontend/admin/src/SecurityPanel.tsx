import { useEffect, useRef, useState, type FormEvent } from 'react'
import { CircleQuestionMark, Laptop, LogOut, MonitorSmartphone, Smartphone, Tablet } from 'lucide-react'
import { getSessionDevice } from '../../shared/sessionDevice.mts'
import AdminConfirmDialog from './AdminConfirmDialog'
import { authApi, type AuthenticationResponse, type AuthSessionInfo, type SecurityState, type TwoFactorSetup } from './api/auth'
import { ApiError } from './api/client'
import { usePreferences } from './preferences'

const inputClass = 'w-full rounded-lg border border-border bg-surface-2 px-3 py-2 text-sm'
const buttonClass = 'rounded-lg bg-primary px-3 py-2 text-sm font-semibold text-white disabled:opacity-60'
const secondaryClass = 'rounded-lg border border-border bg-surface-2 px-3 py-2 text-sm font-semibold disabled:opacity-60'
const dangerClass = 'rounded-lg border border-danger/30 bg-danger/10 px-3 py-2 text-sm font-semibold text-danger disabled:opacity-60'
const sessionActionClass = 'inline-flex min-h-10 items-center justify-center gap-2 rounded-lg border px-3 py-2 text-sm font-semibold enabled:hover:border-danger/40 enabled:hover:bg-danger/10 enabled:hover:text-danger'
const sessionDeviceIcons = {
  computerDevice: Laptop,
  phoneDevice: Smartphone,
  tabletDevice: Tablet,
  unknownDevice: CircleQuestionMark,
}

interface SecurityConfirmation {
  section: 'twoFactor' | 'sessions'
  title: string
  description: string
  target?: string
  submit: () => Promise<void>
  success?: string
}

export default function SecurityPanel({ onSessionChanged, onSessionEnded }: {
  onSessionChanged: (session: AuthenticationResponse) => void
  onSessionEnded: () => void
}) {
  const { language, t } = usePreferences()
  const date = new Intl.DateTimeFormat(language, { dateStyle: 'medium', timeStyle: 'short' })
  const [security, setSecurity] = useState<SecurityState | null>(null)
  const [sessions, setSessions] = useState<AuthSessionInfo[] | null>(null)
  const [setup, setSetup] = useState<TwoFactorSetup | null>(null)
  const [recoveryCodes, setRecoveryCodes] = useState<string[]>([])
  const [code, setCode] = useState('')
  const [disablingTwoFactor, setDisablingTwoFactor] = useState(false)
  const [disablePassword, setDisablePassword] = useState('')
  const [currentPassword, setCurrentPassword] = useState('')
  const [newPassword, setNewPassword] = useState('')
  const [confirmPassword, setConfirmPassword] = useState('')
  const [loading, setLoading] = useState(true)
  const [revision, setRevision] = useState(0)
  const [loadFailed, setLoadFailed] = useState(false)
  const [busySection, setBusySection] = useState<'password' | 'twoFactor' | 'sessions' | null>(null)
  const [feedback, setFeedback] = useState<{ section: 'password' | 'twoFactor' | 'sessions'; text: string; error: boolean } | null>(null)
  const [confirmation, setConfirmation] = useState<SecurityConfirmation | null>(null)
  const working = useRef(false)

  useEffect(() => {
    const request = new AbortController()
    void Promise.allSettled([authApi.getSecurity(request.signal), authApi.getSessions(request.signal)])
      .then(([status, sessionList]) => {
        if (request.signal.aborted) return
        setSecurity(status.status === 'fulfilled' ? status.value : null)
        setSessions(sessionList.status === 'fulfilled' ? sessionList.value : null)
        setLoadFailed(status.status === 'rejected' || sessionList.status === 'rejected')
        setLoading(false)
      })
    return () => request.abort()
  }, [revision])

  const reload = () => {
    setLoading(true)
    setLoadFailed(false)
    setRevision((value) => value + 1)
  }

  const run = async (section: NonNullable<typeof busySection>, work: () => Promise<void>, success?: string) => {
    if (working.current) return false
    working.current = true
    setBusySection(section)
    setFeedback(null)
    try {
      await work()
      if (success) setFeedback({ section, text: success, error: false })
      return true
    } catch (error) {
      setFeedback({ section, text: error instanceof ApiError ? error.message : t('securityActionFailed'), error: true })
      return false
    } finally {
      working.current = false
      setBusySection(null)
    }
  }

  const openConfirmation = (action: SecurityConfirmation) => {
    setFeedback(null)
    setConfirmation(action)
  }

  const sectionFeedback = (section: NonNullable<typeof busySection>) => feedback?.section === section && confirmation?.section !== section && (
    <p role={feedback.error ? 'alert' : 'status'} className={`text-sm ${feedback.error ? 'text-danger' : 'text-secondary'}`}>
      {feedback.text}
    </p>
  )

  const changePassword = (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault()
    if (newPassword !== confirmPassword) {
      setFeedback({ section: 'password', text: t('passwordMismatch'), error: true })
      return
    }
    void run('password', async () => {
      const session = await authApi.changePassword(currentPassword, newPassword, confirmPassword)
      onSessionChanged(session)
      setCurrentPassword('')
      setNewPassword('')
      setConfirmPassword('')
      reload()
    }, t('passwordChanged'))
  }

  const busy = busySection !== null || loading
  const hasOtherSessions = sessions?.some((session) => session.isCurrent) && sessions.some((session) => !session.isCurrent)
  const orderedSessions = sessions && [...sessions].sort((first, second) => Number(second.isCurrent) - Number(first.isCurrent))

  return <div className="grid gap-4">
    {loading && <p role="status" className="text-sm text-text-muted">{t('loadingSecurity')}</p>}
    {loadFailed && <div role="alert" className="flex flex-wrap items-center gap-2 text-sm text-danger">
      {t('unableLoadSecurity')} <button type="button" className="underline" onClick={reload}>{t('retry')}</button>
    </div>}

    <section className="management-panel grid gap-3 p-4 sm:p-5" aria-labelledby="admin-password-title">
      <h2 id="admin-password-title" className="font-heading text-lg font-bold">{t('changePassword')}</h2>
      {security?.hasPassword === false ? <p className="text-sm text-text-muted">{t('noPassword')}</p> : <form onSubmit={changePassword} className="grid max-w-lg gap-3">
        <label className="grid gap-1 text-sm font-semibold">{t('currentPassword')}
          <input className={inputClass} autoComplete="current-password" type="password" required disabled={busy}
            value={currentPassword} onChange={(event) => setCurrentPassword(event.target.value)} />
        </label>
        <label className="grid gap-1 text-sm font-semibold">{t('newPassword')}
          <input className={inputClass} autoComplete="new-password" type="password" minLength={8} required disabled={busy}
            value={newPassword} onChange={(event) => setNewPassword(event.target.value)} />
        </label>
        <label className="grid gap-1 text-sm font-semibold">{t('confirmNewPassword')}
          <input className={inputClass} autoComplete="new-password" type="password" minLength={8} required disabled={busy}
            value={confirmPassword} onChange={(event) => setConfirmPassword(event.target.value)} />
        </label>
        <button disabled={busy} className={`${buttonClass} justify-self-start`}>{t(busySection === 'password' ? 'saving' : 'changePassword')}</button>
      </form>}
      {sectionFeedback('password')}
    </section>

    <section className="management-panel grid gap-3 p-4 sm:p-5" aria-labelledby="admin-2fa-title">
      <h2 id="admin-2fa-title" className="font-heading text-lg font-bold">{t('twoFactor')}</h2>
      {security && <p className="text-sm text-text-muted">{t(security.twoFactorEnabled ? 'twoFactorEnabled' : 'twoFactorDisabled')}</p>}
      {security?.twoFactorEnabled === false && !setup && (
        <button type="button" disabled={busy} className={`${buttonClass} justify-self-start`}
          onClick={() => void run('twoFactor', async () => setSetup(await authApi.setupTwoFactor()))}>{t('setUpTwoFactor')}</button>
      )}
      {setup && <form className="grid max-w-lg gap-3" onSubmit={(event) => {
        event.preventDefault()
        void run('twoFactor', async () => {
          const result = await authApi.enableTwoFactor(code.trim())
          setRecoveryCodes(result.recoveryCodes)
          setSetup(null)
          setCode('')
          reload()
        }, t('twoFactorEnabled'))
      }}>
        <p className="text-sm text-text-muted">{t('twoFactorSetupHint')}</p>
        <code className="select-all break-all rounded-lg bg-surface-2 p-3 text-sm">{setup.sharedKey}</code>
        <label className="grid gap-1 text-sm font-semibold">{t('twoFactorCode')}
          <input className={inputClass} value={code} onChange={(event) => setCode(event.target.value)} disabled={busy}
            required pattern="[0-9]{6}" inputMode="numeric" autoComplete="one-time-code" maxLength={6} />
        </label>
        <div className="flex flex-wrap gap-2">
          <button disabled={busy || !/^\d{6}$/.test(code)} className={buttonClass}>{t('enableTwoFactor')}</button>
          <button type="button" disabled={busy} className={secondaryClass} onClick={() => { setSetup(null); setCode('') }}>{t('cancel')}</button>
        </div>
      </form>}
      {security?.twoFactorEnabled && <>
        <p className="text-sm text-text-muted">{t('recoveryCodesRemaining').replace('{count}', security.recoveryCodesRemaining.toLocaleString(language))}</p>
        <div className="flex flex-wrap gap-2">
          <button type="button" aria-haspopup="dialog" className={secondaryClass} disabled={busy || recoveryCodes.length > 0}
            onClick={() => openConfirmation({ section: 'twoFactor', title: t('regenerateRecoveryCodes'),
              description: t('regenerateRecoveryConfirm'), submit: async () => {
                setRecoveryCodes((await authApi.regenerateRecoveryCodes()).recoveryCodes)
                reload()
              } })}>
            {t('regenerateRecoveryCodes')}
          </button>
          {security.hasPassword && !disablingTwoFactor && <button type="button" className={dangerClass} disabled={busy}
            onClick={() => setDisablingTwoFactor(true)}>{t('disableTwoFactor')}</button>}
        </div>
      </>}
      {disablingTwoFactor && <form className="grid max-w-lg gap-3" onSubmit={(event) => {
        event.preventDefault()
        void run('twoFactor', async () => {
          await authApi.disableTwoFactor(disablePassword)
          setDisablePassword('')
          onSessionEnded()
        })
      }}>
        <label className="grid gap-1 text-sm font-semibold">{t('currentPassword')}
          <input type="password" autoComplete="current-password" className={inputClass} value={disablePassword} disabled={busy}
            required onChange={(event) => setDisablePassword(event.target.value)} />
        </label>
        <div className="flex flex-wrap gap-2">
          <button className={dangerClass} disabled={busy || !disablePassword}>{t('disableTwoFactorSignOut')}</button>
          <button type="button" className={secondaryClass} disabled={busy} onClick={() => { setDisablingTwoFactor(false); setDisablePassword('') }}>{t('cancel')}</button>
        </div>
      </form>}
      {recoveryCodes.length > 0 && <div className="grid gap-3 rounded-lg border border-warning/30 bg-warning/10 p-3">
        <p className="text-sm font-semibold">{t('saveRecoveryCodes')}</p>
        <ul className="grid select-all gap-1 font-mono text-sm sm:grid-cols-2">
          {recoveryCodes.map((entry) => <li key={entry}>{entry}</li>)}
        </ul>
        <button type="button" className={`${secondaryClass} justify-self-start`} onClick={() => setRecoveryCodes([])}>{t('recoveryCodesSaved')}</button>
      </div>}
      {sectionFeedback('twoFactor')}
    </section>

    <section className="management-panel @container grid min-w-0 gap-4 p-4 sm:p-5" aria-labelledby="admin-sessions-title" aria-busy={loading}>
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div className="flex min-w-0 items-center gap-3">
          <span className="grid size-10 shrink-0 place-items-center rounded-xl bg-primary/10 text-primary-light">
            <MonitorSmartphone size={20} aria-hidden="true" />
          </span>
          <h2 id="admin-sessions-title" className="font-heading text-lg font-bold">{t('activeSessions')}</h2>
          {sessions && <span className="shrink-0 rounded-full border border-border bg-surface-2 px-2 py-0.5 text-xs font-semibold tabular-nums text-text-muted">
            {sessions.length.toLocaleString(language)}
          </span>}
        </div>
        {hasOtherSessions && <button type="button" aria-haspopup="dialog" className={`${sessionActionClass} border-danger/25 text-danger`} disabled={busy}
          onClick={() => openConfirmation({ section: 'sessions', title: t('revokeOtherSessions'), description: t('revokeOtherSessionsConfirm'),
            submit: async () => { await authApi.revokeOtherSessions(); reload() }, success: t('sessionsRevoked') })}>
          <LogOut size={15} aria-hidden="true" />
          {t('revokeOtherSessions')}
        </button>}
      </div>
      {orderedSessions?.length === 0 && <p className="rounded-xl border border-dashed border-border px-4 py-6 text-center text-sm text-text-muted">{t('noSessions')}</p>}
      {orderedSessions && orderedSessions.length > 0 && <ul className="grid gap-2.5">
        {orderedSessions.map((session) => {
          const { type: deviceType, browser, operatingSystem } = getSessionDevice(session.device)
          const DeviceIcon = sessionDeviceIcons[deviceType]
          const clientLabel = `${browser ?? t('unknownBrowser')} · ${operatingSystem ?? t('unknownOperatingSystem')}`
          const deviceLabel = t(deviceType)
          const sessionLabel = `${deviceLabel} · ${clientLabel}`

          return <li key={session.sessionId} className={`grid min-w-0 gap-3 rounded-xl border p-3 sm:p-4 @3xl:grid-cols-[minmax(0,1fr)_17rem_10.5rem] @3xl:items-center @3xl:gap-4 ${session.isCurrent ? 'border-primary/40 bg-primary/5' : 'border-border bg-surface-2/45'}`}>
            <div className="flex min-w-0 items-center gap-3">
              <span className={`grid size-11 shrink-0 place-items-center rounded-xl ${session.isCurrent ? 'bg-primary/15 text-primary-light' : 'bg-surface-3 text-text-muted'}`}>
                <DeviceIcon size={20} aria-hidden="true" />
              </span>
              <div className="min-w-0">
                <div className="flex flex-wrap items-center gap-x-2 gap-y-1">
                  <p className="text-sm font-semibold" title={session.device ?? undefined}>{deviceLabel}</p>
                  {session.isCurrent && <span className="inline-flex items-center gap-1.5 rounded-full bg-primary/10 px-2 py-0.5 text-xs font-semibold text-primary-light">
                    <span className="size-1.5 rounded-full bg-current" aria-hidden="true" />
                    {t('currentSession')}
                  </span>}
                </div>
                <p className="mt-1 text-sm text-text-muted">{clientLabel}</p>
              </div>
            </div>
            <dl className="grid min-w-0 grid-cols-2 gap-3 border-t border-border pt-3 @3xl:border-t-0 @3xl:pt-0">
              <div>
                <dt className="text-xs text-text-muted">{t('sessionLastActive')}</dt>
                <dd className="mt-1 text-xs font-medium tabular-nums"><time dateTime={session.lastSeenAtUtc}>{date.format(new Date(session.lastSeenAtUtc))}</time></dd>
              </div>
              <div>
                <dt className="text-xs text-text-muted">{t('sessionExpires')}</dt>
                <dd className="mt-1 text-xs font-medium tabular-nums"><time dateTime={session.expiresAtUtc}>{date.format(new Date(session.expiresAtUtc))}</time></dd>
              </div>
            </dl>
            {!session.isCurrent && <button type="button" aria-haspopup="dialog" aria-label={`${t('revokeSession')} · ${sessionLabel}`} className={`${sessionActionClass} justify-self-end border-border bg-surface text-text-muted`} disabled={busy}
              onClick={() => openConfirmation({ section: 'sessions', title: t('revokeSession'), description: t('revokeSessionConfirm'),
                target: sessionLabel,
                submit: async () => { await authApi.revokeSession(session.sessionId); reload() }, success: t('sessionRevoked') })}>
              <LogOut size={15} aria-hidden="true" />
              {t('revokeSession')}
            </button>}
          </li>
        })}
      </ul>}
      {sectionFeedback('sessions')}
    </section>
    {confirmation && <AdminConfirmDialog title={confirmation.title} description={confirmation.description}
      target={confirmation.target} tone={confirmation.section === 'sessions' ? 'danger' : 'warning'}
      saving={busySection !== null} error={feedback?.section === confirmation.section && feedback.error ? feedback.text : null}
      onClose={() => setConfirmation(null)} onConfirm={() => {
        void run(confirmation.section, confirmation.submit, confirmation.success).then((succeeded) => {
          if (succeeded) setConfirmation(null)
        })
      }} />}
  </div>
}
