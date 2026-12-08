import { useEffect, useState, type FormEvent } from 'react'
import { QRCodeSVG } from 'qrcode.react'
import { authApi, type AuthSessionInfo, type RecoveryCodes, type SecurityState, type TwoFactorSetup } from '../../api/auth'
import { ApiError } from '../../api/client'
import { useAuth } from '../../auth/useAuth'
import { Mascot } from 'page-mascot'
import { usePreferences } from '../../preferences'
import { getSessionDevice } from '../../../../shared/sessionDevice.mts'

const revokeButtonClass = 'shrink-0 rounded-lg border-2 border-danger/50 px-3 py-2 text-sm font-semibold text-danger transition-colors hover:border-danger hover:bg-danger/10 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-danger focus-visible:ring-offset-2 focus-visible:ring-offset-surface'
const passwordInputClass = 'min-w-0 rounded-lg border border-border bg-surface-2 px-3 py-2 text-text'
const twoFactorButtonClass = 'rounded bg-primary px-3 py-2 text-sm font-semibold text-white disabled:opacity-60'

function SessionDeviceIcon({ deviceType }: { deviceType: ReturnType<typeof getSessionDevice>['type'] }) {
  const icons = {
    computerDevice: <><rect x="4" y="3" width="16" height="12" rx="2" /><path d="m4 15-2 5h20l-2-5M9 20h6" /></>,
    phoneDevice: <><rect x="7" y="2" width="10" height="20" rx="2" /><path d="M10 5h4M11 19h2" /></>,
    tabletDevice: <><rect x="4" y="2" width="16" height="20" rx="2" /><path d="M11 18h2" /></>,
    unknownDevice: <><rect x="3" y="3" width="18" height="18" rx="4" /><path d="M9.5 9a2.5 2.5 0 1 1 4.2 1.8c-.9.8-1.7 1.2-1.7 2.7M12 17h.01" /></>,
  }
  return <svg viewBox="0 0 24 24" className="h-6 w-6" fill="none" stroke="currentColor" strokeWidth="1.8" strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">{icons[deviceType]}</svg>
}

export default function SecuritySettingsPage() {
  const { language, t } = usePreferences()
  const sessionDateFormat = new Intl.DateTimeFormat(language === 'vi' ? 'vi-VN' : 'en-US', { dateStyle: 'short', timeStyle: 'short' })
  const { session, changePassword } = useAuth()
  const [security, setSecurity] = useState<SecurityState | null>(null)
  const [securityLoadFailed, setSecurityLoadFailed] = useState(false)
  const [sessions, setSessions] = useState<AuthSessionInfo[]>([])
  const [setup, setSetup] = useState<TwoFactorSetup | null>(null)
  const [code, setCode] = useState('')
  const [codes, setCodes] = useState<RecoveryCodes | null>(null)
  const [twoFactorBusy, setTwoFactorBusy] = useState(false)
  const [twoFactorError, setTwoFactorError] = useState<string | null>(null)
  const [currentPassword, setCurrentPassword] = useState('')
  const [newPassword, setNewPassword] = useState('')
  const [confirmPassword, setConfirmPassword] = useState('')
  const [isChangingPassword, setIsChangingPassword] = useState(false)
  const [passwordChanged, setPasswordChanged] = useState(false)
  const [changePasswordError, setChangePasswordError] = useState<string | null>(null)
  const [passwordLinkStatus, setPasswordLinkStatus] = useState<'idle' | 'sending' | 'sent'>('idle')
  const [passwordLinkError, setPasswordLinkError] = useState<string | null>(null)
  const hasPassword = security?.hasPassword
  const passwordStatusKnown = typeof hasPassword === 'boolean'
  const needsPassword = hasPassword === false
  const verifiedEmail = session?.user.emailConfirmed ? session.user.email : null

  const load = () => {
    void authApi.security().then(setSecurity).catch(() => setSecurityLoadFailed(true))
    void authApi.sessions().then(setSessions)
  }
  useEffect(load, [])

  const updatePassword = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault()
    if (isChangingPassword) return

    setIsChangingPassword(true)
    setPasswordChanged(false)
    setChangePasswordError(null)
    try {
      await changePassword({ currentPassword, newPassword, confirmPassword })
      setCurrentPassword('')
      setNewPassword('')
      setConfirmPassword('')
      setPasswordChanged(true)
      load()
    } catch (error) {
      setChangePasswordError(error instanceof ApiError ? error.message : t('unableChangePassword'))
    } finally {
      setIsChangingPassword(false)
    }
  }

  const sendPasswordSetupLink = async () => {
    if (!needsPassword || !verifiedEmail || passwordLinkStatus === 'sending') return

    setPasswordLinkStatus('sending')
    setPasswordLinkError(null)
    try {
      await authApi.requestPasswordReset(verifiedEmail)
      setPasswordLinkStatus('sent')
    } catch (error) {
      setPasswordLinkError(error instanceof ApiError ? error.message : t('passwordSetupEmailFailed'))
      setPasswordLinkStatus('idle')
    }
  }

  const runTwoFactorAction = async (action: () => Promise<void>) => {
    if (twoFactorBusy) return

    setTwoFactorBusy(true)
    setTwoFactorError(null)
    try {
      await action()
    } catch (error) {
      setTwoFactorError(error instanceof ApiError ? error.message : t('unableUpdateTwoFactor'))
    } finally {
      setTwoFactorBusy(false)
    }
  }

  const enableTwoFactor = (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault()
    void runTwoFactorAction(async () => {
      const result = await authApi.enableTwoFactor(code)
      setCodes(result)
      setSetup(null)
      setCode('')
      setSecurity(current => current && { ...current, twoFactorEnabled: true, recoveryCodesRemaining: result.recoveryCodes.length })
    })
  }

  return <main className="mx-auto max-w-2xl space-y-6 p-6 text-text"><div className="flex items-center gap-4"><Mascot directions="/mascots/knight-directions.webp" reactions="/mascots/knight-reactions.webp" size={64} label="Security Knight Mascot" /><h1 className="text-2xl font-bold">{t('accountSecurity')}</h1></div>
    <section className="space-y-3 rounded-xl border border-border bg-surface p-4" aria-labelledby="password-settings-title">
      <h2 id="password-settings-title" className="font-bold">{t(passwordStatusKnown ? needsPassword ? 'setPassword' : 'changePassword' : 'password')}</h2>
      {!passwordStatusKnown && (securityLoadFailed || security ? (
        <div className="flex flex-wrap items-center gap-3 text-sm">
          <p role="alert">{t('unableLoadPasswordStatus')}</p>
          <button type="button" className="font-semibold text-primary" onClick={() => { setSecurity(null); setSecurityLoadFailed(false); load() }}>{t('retry')}</button>
        </div>
      ) : <p role="status" className="text-sm text-text-muted">{t('loading')}</p>)}
      {needsPassword && (
        <>
          <p className="text-sm text-text-muted">
            {verifiedEmail ? t('passwordSetupDescription').replace('{email}', () => verifiedEmail) : t('passwordSetupEmailRequired')}
          </p>
          {verifiedEmail && passwordLinkStatus !== 'sent' && (
            <button type="button" className="rounded bg-primary px-3 py-2 text-white disabled:opacity-60" disabled={passwordLinkStatus === 'sending'} onClick={() => void sendPasswordSetupLink()}>
              {t(passwordLinkStatus === 'sending' ? 'pleaseWait' : 'setPassword')}
            </button>
          )}
          {passwordLinkStatus === 'sent' && <p role="status" className="text-sm text-secondary">{t('passwordSetupEmailSent')}</p>}
          {passwordLinkError && <p role="alert" className="text-sm text-danger">{passwordLinkError}</p>}
        </>
      )}
      {hasPassword === true && (
        <>
          <form onSubmit={(event) => void updatePassword(event)}>
            <fieldset disabled={isChangingPassword} className="grid grid-cols-1 gap-3 sm:grid-cols-3">
              <label className="flex min-w-0 flex-col gap-1 text-sm">{t('currentPassword')}
                <input required className={passwordInputClass} name="currentPassword" type="password" autoComplete="current-password" value={currentPassword} onChange={(event) => setCurrentPassword(event.target.value)} />
              </label>
              <label className="flex min-w-0 flex-col gap-1 text-sm">{t('newPassword')}
                <input required minLength={8} className={passwordInputClass} name="newPassword" type="password" autoComplete="new-password" value={newPassword} onChange={(event) => setNewPassword(event.target.value)} />
              </label>
              <label className="flex min-w-0 flex-col gap-1 text-sm">{t('confirmNewPassword')}
                <input required minLength={8} className={passwordInputClass} name="confirmPassword" type="password" autoComplete="new-password" value={confirmPassword} onChange={(event) => setConfirmPassword(event.target.value)} />
              </label>
              <button type="submit" className="justify-self-start rounded bg-primary px-3 py-2 text-white disabled:opacity-60 sm:col-span-3 sm:justify-self-end">{t(isChangingPassword ? 'saving' : 'changePassword')}</button>
            </fieldset>
          </form>
          {passwordChanged && <p role="status" className="text-sm text-secondary">{t('passwordChanged')}</p>}
          {changePasswordError && <p role="alert" className="text-sm text-danger">{changePasswordError}</p>}
        </>
      )}
    </section>
    <section className="rounded-xl border border-border bg-surface p-4 sm:p-5" aria-labelledby="active-sessions-title">
      <div className="mb-4">
        <div className="flex items-center gap-2">
          <h2 id="active-sessions-title" className="text-lg font-bold">{t('activeSessions')}</h2>
          <span className="rounded-full bg-surface-2 px-2.5 py-0.5 text-sm font-semibold text-text-muted">{security?.activeSessionCount ?? 0}</span>
        </div>
        <p className="mt-1 text-sm text-text-muted">{t('activeSessionsDescription')}</p>
      </div>
      <ul className="max-h-[32rem] space-y-3 overflow-y-auto p-1">
        {sessions.map(session => {
          const { type: deviceType, browser, operatingSystem } = getSessionDevice(session.device)
          const clientLabel = `${browser ?? t('unknownBrowser')} · ${operatingSystem ?? t('unknownOperatingSystem')}`
          return <li key={session.sessionId} className={`flex flex-wrap items-center gap-3 rounded-xl border p-3 sm:p-4 ${session.isCurrent ? 'border-primary/40 bg-primary/5' : 'border-border bg-surface'}`}>
            <span className={`flex h-12 w-12 shrink-0 items-center justify-center rounded-xl ${session.isCurrent ? 'bg-primary/15 text-primary' : 'bg-surface-2 text-text-muted'}`}>
              <SessionDeviceIcon deviceType={deviceType} />
            </span>
            <div className="min-w-0 flex-1 basis-40">
              <div className="flex flex-wrap items-center gap-2">
                <p className="font-semibold" title={session.device ?? undefined}>{t(deviceType)}</p>
                {session.isCurrent && <span className="rounded-full bg-primary/15 px-2 py-0.5 text-xs font-semibold text-primary">{t('currentSession')}</span>}
              </div>
              <p className="mt-1 text-sm text-text-muted">{clientLabel}</p>
              <p className="mt-1 text-xs text-text-muted">{t('sessionLastActive')}: <time dateTime={session.lastSeenAtUtc}>{sessionDateFormat.format(new Date(session.lastSeenAtUtc))}</time></p>
            </div>
            {!session.isCurrent && <button type="button" className={`ml-auto ${revokeButtonClass}`} aria-label={`${t('revokeSession')} · ${t(deviceType)} · ${clientLabel}`} onClick={() => void authApi.revokeSession(session.sessionId).then(load)}>{t('revokeSession')}</button>}
          </li>
        })}
      </ul>
      <div className="mt-4 flex justify-end border-t border-border pt-4">
        <button type="button" className={revokeButtonClass} onClick={() => void authApi.revokeOtherSessions().then(load)}>{t('revokeOtherSessions')}</button>
      </div>
    </section>
    <section className="space-y-3 rounded-xl border border-border bg-surface p-4" aria-labelledby="two-factor-title">
      <h2 id="two-factor-title" className="font-bold">{t('twoFactorAuthentication')}</h2>
      {security?.twoFactorEnabled === false && !setup && (
        <button type="button" className={twoFactorButtonClass} disabled={twoFactorBusy}
          onClick={() => void runTwoFactorAction(async () => setSetup(await authApi.setupTwoFactor()))}>
          {t('setUpTwoFactor')}
        </button>
      )}
      {setup && (
        <form onSubmit={enableTwoFactor} className="space-y-3">
          <p className="text-sm text-text-muted">{t('twoFactorSetupHint')}</p>
          <div className="flex flex-wrap items-start gap-4">
            <QRCodeSVG value={setup.otpauthUri} title={t('twoFactorQrCode')} size={176} marginSize={4}
              className="h-auto max-w-full rounded-lg border border-border" />
            <div className="min-w-0 space-y-1 text-sm">
              <p className="font-semibold">{t('twoFactorSetupKey')}</p>
              <code className="block select-all break-all rounded-lg bg-surface-2 px-3 py-2">{setup.sharedKey}</code>
            </div>
          </div>
          <label className="flex w-fit max-w-full flex-col gap-1 text-sm">
            {t('twoFactorVerificationCode')}
            <input required className={passwordInputClass} inputMode="numeric" autoComplete="one-time-code"
              value={code} onChange={event => setCode(event.target.value)} disabled={twoFactorBusy} />
          </label>
          <button type="submit" className={twoFactorButtonClass} disabled={twoFactorBusy || !code.trim()}>{t('enableTwoFactor')}</button>
        </form>
      )}
      {security?.twoFactorEnabled && (
        <button type="button" className={twoFactorButtonClass} disabled={twoFactorBusy}
          onClick={() => void runTwoFactorAction(async () => setCodes(await authApi.regenerateRecoveryCodes()))}>
          {t('regenerateRecoveryCodes')}
        </button>
      )}
      {twoFactorError && <p role="alert" className="text-sm text-danger">{twoFactorError}</p>}
      {codes && <div role="status" className="space-y-1 rounded bg-yellow-100 p-3 text-black">
        <p>{t('saveRecoveryCodes')}</p>
        <p>{codes.recoveryCodes.join(', ')}</p>
      </div>}
    </section>
  </main>
}
