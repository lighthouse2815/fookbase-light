import { useEffect, useRef, useState, type FormEvent } from 'react'
import { authApi, type AuthenticationResponse, type AuthSessionInfo, type SecurityState, type TwoFactorSetup } from './api/auth'
import { ApiError } from './api/client'
import { usePreferences } from './preferences'

const inputClass = 'w-full rounded-lg border border-border bg-surface-2 px-3 py-2 text-sm'
const buttonClass = 'rounded-lg bg-primary px-3 py-2 text-sm font-semibold text-white disabled:opacity-60'
const secondaryClass = 'rounded-lg border border-border bg-surface-2 px-3 py-2 text-sm font-semibold disabled:opacity-60'
const dangerClass = 'rounded-lg border border-danger/30 bg-danger/10 px-3 py-2 text-sm font-semibold text-danger disabled:opacity-60'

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
    if (working.current) return
    working.current = true
    setBusySection(section)
    setFeedback(null)
    try {
      await work()
      if (success) setFeedback({ section, text: success, error: false })
    } catch (error) {
      setFeedback({ section, text: error instanceof ApiError ? error.message : t('securityActionFailed'), error: true })
    } finally {
      working.current = false
      setBusySection(null)
    }
  }

  const sectionFeedback = (section: NonNullable<typeof busySection>) => feedback?.section === section && (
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
          <button type="button" className={secondaryClass} disabled={busy || recoveryCodes.length > 0} onClick={() => {
            if (!window.confirm(t('regenerateRecoveryConfirm'))) return
            void run('twoFactor', async () => {
              setRecoveryCodes((await authApi.regenerateRecoveryCodes()).recoveryCodes)
              reload()
            })
          }}>{t('regenerateRecoveryCodes')}</button>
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

    <section className="management-panel grid gap-3 p-4 sm:p-5" aria-labelledby="admin-sessions-title">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <h2 id="admin-sessions-title" className="font-heading text-lg font-bold">{t('activeSessions')}</h2>
        {hasOtherSessions && <button type="button" className={dangerClass} disabled={busy} onClick={() => {
          if (window.confirm(t('revokeOtherSessionsConfirm'))) {
            void run('sessions', async () => { await authApi.revokeOtherSessions(); reload() }, t('sessionsRevoked'))
          }
        }}>{t('revokeOtherSessions')}</button>}
      </div>
      {sessions?.length === 0 && <p className="text-sm text-text-muted">{t('noSessions')}</p>}
      {sessions && sessions.length > 0 && <ul className="divide-y divide-border">
        {sessions.map((session) => <li key={session.sessionId} className="flex flex-wrap items-start justify-between gap-2 py-3">
          <div className="min-w-0 flex-1">
            <p className="text-sm font-semibold [overflow-wrap:anywhere]">{session.device || t('unknownDevice')}</p>
            {session.isCurrent && <p className="text-xs font-semibold text-secondary">{t('currentSession')}</p>}
            <p className="mt-1 text-xs text-text-muted">{t('sessionLastActive')} · <time dateTime={session.lastSeenAtUtc}>{date.format(new Date(session.lastSeenAtUtc))}</time></p>
            <p className="text-xs text-text-muted">{t('sessionExpires')} · <time dateTime={session.expiresAtUtc}>{date.format(new Date(session.expiresAtUtc))}</time></p>
          </div>
          {!session.isCurrent && <button type="button" className={dangerClass} disabled={busy} onClick={() => {
            if (window.confirm(t('revokeSessionConfirm'))) {
              void run('sessions', async () => { await authApi.revokeSession(session.sessionId); reload() }, t('sessionRevoked'))
            }
          }}>{t('revokeSession')}</button>}
        </li>)}
      </ul>}
      {sectionFeedback('sessions')}
    </section>
  </div>
}
