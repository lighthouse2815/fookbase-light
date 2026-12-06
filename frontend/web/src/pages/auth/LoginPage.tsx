import { useEffect, useRef, useState, type FormEvent } from 'react'
import { Link, Navigate, useLocation, useNavigate, useSearchParams } from 'react-router-dom'
import { authApi, type RegistrationChallenge, type RegistrationGender } from '../../api/auth'
import { ApiError, apiBaseUrl } from '../../api/client'
import { maximumDisplayNameLength } from '../../api/users'
import { clearAuthSession } from '../../auth/session'
import { useAuth } from '../../auth/useAuth'
import { PreferenceControls, usePreferences } from '../../preferences'
import { adProposalsPath } from '../../routes/paths'
import BrandIcon from '../../shared/components/BrandIcon'
import { Mascot } from 'page-mascot'
import LoginCatEarRibbon from './LoginCatEarRibbon'
import LoginFightArtwork from './LoginFightArtwork'
import LoginFormTransition from './LoginFormTransition'
import './loginPage.css'

const googleReturnPathKey = 'fookbase.googleReturnPath'

export default function LoginPage() {
  const { session, signIn, completeGoogleSignIn, linkGoogleSignIn, completeTwoFactor, signUp, completeRegistration, resendRegistration } = useAuth()
  const { t } = usePreferences()
  const [isMarqueePaused, setIsMarqueePaused] = useState(false)
  const marqueeTrack = useRef<HTMLDivElement>(null)
  const marqueeGroup = useRef<HTMLDivElement>(null)
  const location = useLocation()
  const navigate = useNavigate()
  const [searchParams, setSearchParams] = useSearchParams()
  const googleCompletionCode = searchParams.get('provider') === 'google' ? searchParams.get('code') : null
  const [returnToAdProposals] = useState(() => location.state?.returnTo === adProposalsPath ||
    sessionStorage.getItem(googleReturnPathKey) === adProposalsPath)
  const accountMode = searchParams.get('mode')
  const googleCallbackNeedsInput = accountMode === 'link' || accountMode === 'register'
  const [isRegistering, setIsRegistering] = useState(false)
  const [email, setEmail] = useState(() => searchParams.get('email') ?? '')
  const [firstName, setFirstName] = useState('')
  const [lastName, setLastName] = useState('')
  const [birthDay, setBirthDay] = useState('')
  const [birthMonth, setBirthMonth] = useState('')
  const [birthYear, setBirthYear] = useState('')
  const [gender, setGender] = useState<RegistrationGender | ''>(() =>
    googleCompletionCode && accountMode === 'register' ? '' : 'preferNotToSay')
  const [registrationChallenge, setRegistrationChallenge] = useState<RegistrationChallenge | null>(null)
  const [registrationCode, setRegistrationCode] = useState('')
  const [isResettingPhone, setIsResettingPhone] = useState(false)
  const [passwordResetCode, setPasswordResetCode] = useState('')
  const [password, setPassword] = useState('')
  const [confirmPassword, setConfirmPassword] = useState('')
  const [isPasswordVisible, setIsPasswordVisible] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const [notice, setNotice] = useState<string | null>(null)
  const [isSubmitting, setIsSubmitting] = useState(false)
  const [twoFactorChallenge, setTwoFactorChallenge] = useState<string | null>(null)
  const [twoFactorCode, setTwoFactorCode] = useState('')
  const [verificationState, setVerificationState] = useState<'loading' | 'success' | 'error'>('loading')
  const [googleEnabled, setGoogleEnabled] = useState(false)
  const [isCompletingGoogle, setIsCompletingGoogle] = useState(
    () => Boolean(googleCompletionCode && !googleCallbackNeedsInput))
  const [googleLinkCompletion, setGoogleLinkCompletion] = useState(() =>
    accountMode === 'link' && googleCompletionCode
      ? { code: googleCompletionCode, email: searchParams.get('email') ?? '' }
      : null)
  const [googleRegistrationCode, setGoogleRegistrationCode] = useState(() =>
    accountMode === 'register' ? googleCompletionCode : null)
  const completedGoogleCodes = useRef(new Set<string>())
  const submitRef = useRef(false)
  const [now, setNow] = useState(Date.now)
  const resendSeconds = registrationChallenge ? Math.max(0, Math.ceil((Date.parse(registrationChallenge.resendAvailableAtUtc) - now) / 1000)) : 0
  const registrationExpired = Boolean(registrationChallenge && Date.parse(registrationChallenge.expiresAtUtc) <= now)

  useEffect(() => {
    if (!registrationChallenge) return
    const timer = window.setInterval(() => setNow(Date.now()), 1000)
    return () => window.clearInterval(timer)
  }, [registrationChallenge])

  useEffect(() => {
    const track = marqueeTrack.current
    const group = marqueeGroup.current
    if (!track || !group) return

    const resize = new ResizeObserver(([entry]) => {
      track.style.setProperty('--login-rail-duration', `${entry.contentRect.width / 80}s`)
    })
    resize.observe(group)
    return () => resize.disconnect()
  }, [session, accountMode])

  const linkedEmail = searchParams.get('email') ?? ''
  const linkedToken = searchParams.get('token') ?? ''
  const isRequestingReset = accountMode === 'forgot'
  const isResetting = accountMode === 'reset'
  const isPhoneResetting = isRequestingReset && isResettingPhone
  const isVerifying = accountMode === 'verify'
  const isAccountFlow = isRequestingReset || isResetting || isVerifying
  const isGoogleLinking = googleLinkCompletion !== null
  const isEmbeddedBrowser = /\b(Zalo|FBAN|FBAV|Messenger)\b/i.test(navigator.userAgent)

  useEffect(() => {
    if (session && !isAccountFlow && returnToAdProposals) sessionStorage.removeItem(googleReturnPathKey)
  }, [session, isAccountFlow, returnToAdProposals])

  useEffect(() => {
    if (isAccountFlow || isRegistering || isGoogleLinking || googleRegistrationCode) return

    let isActive = true
    void authApi.providers()
      .then((providers) => {
        if (isActive) setGoogleEnabled(providers.google)
      })
      .catch(() => {
        if (isActive) setGoogleEnabled(false)
      })

    return () => {
      isActive = false
    }
  }, [googleRegistrationCode, isAccountFlow, isGoogleLinking, isRegistering])

  useEffect(() => {
    if (!googleCompletionCode || completedGoogleCodes.current.has(googleCompletionCode)) return

    completedGoogleCodes.current.add(googleCompletionCode)
    window.history.replaceState({}, document.title, window.location.pathname)
    if (googleCallbackNeedsInput) return

    let isActive = true
    void completeGoogleSignIn(googleCompletionCode)
      .then((response) => {
        if (isActive && 'twoFactorRequired' in response) setTwoFactorChallenge(response.challenge)
      })
      .catch((requestError: unknown) => {
        if (isActive) setError(requestError instanceof ApiError ? requestError.message : t('googleCompletionFailed'))
      })
      .finally(() => {
        if (isActive) setIsCompletingGoogle(false)
      })

    return () => {
      isActive = false
    }
  }, [completeGoogleSignIn, googleCallbackNeedsInput, googleCompletionCode, t])

  useEffect(() => {
    if (!isVerifying) return

    if (!linkedEmail || !linkedToken) {
      return
    }

    let isActive = true
    void authApi.verifyEmail(linkedEmail, linkedToken)
      .then(() => {
        if (isActive) setVerificationState('success')
      })
      .catch((requestError: unknown) => {
        if (isActive) {
          setVerificationState('error')
          setError(requestError instanceof ApiError ? requestError.message : t('unableVerify'))
        }
      })

    return () => {
      isActive = false
    }
  }, [isVerifying, linkedEmail, linkedToken, t])

  if (session && !isAccountFlow) return <Navigate to={returnToAdProposals ? adProposalsPath : '/feed'} replace />

  const startGoogleSignIn = () => {
    if (returnToAdProposals) sessionStorage.setItem(googleReturnPathKey, adProposalsPath)
    else sessionStorage.removeItem(googleReturnPathKey)
    window.location.assign(`${apiBaseUrl}/api/auth/google/start?client=web`)
  }

  const finishPasswordReset = (sessionPreserved: boolean) => {
    if (sessionPreserved) {
      navigate('/feed', { replace: true })
      return
    }

    clearAuthSession()
    setPassword('')
    setConfirmPassword('')
    setPasswordResetCode('')
    setIsResettingPhone(false)
    setSearchParams({}, { replace: true })
    setNotice(t('passwordReset'))
  }

  const submit = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault()
    if (submitRef.current) return
    if (registrationChallenge && Date.parse(registrationChallenge.expiresAtUtc) <= Date.now()) { setError(t('verificationCodeExpired')); return }
    submitRef.current = true
    setError(null)
    setNotice(null)
    setIsSubmitting(true)
    const dateOfBirth = `${birthYear}-${birthMonth.padStart(2, '0')}-${birthDay.padStart(2, '0')}`

    try {
      if (twoFactorChallenge) {
        await completeTwoFactor(twoFactorChallenge, twoFactorCode)
      } else if (googleRegistrationCode) {
        if (!gender) {
          setError(t('selectGender'))
          return
        }
        const response = await completeGoogleSignIn(googleRegistrationCode, { dateOfBirth, gender })
        setGoogleRegistrationCode(null)
        if ('twoFactorRequired' in response) setTwoFactorChallenge(response.challenge)
      } else if (isGoogleLinking) {
        const response = await linkGoogleSignIn(googleLinkCompletion.code, password)
        if ('twoFactorRequired' in response) setTwoFactorChallenge(response.challenge)
      } else if (isRequestingReset) {
        if (isPhoneResetting) {
          await authApi.resetPassword({ identifier: email, code: passwordResetCode, password, confirmPassword })
          finishPasswordReset(false)
        } else {
          await authApi.requestPasswordReset(email)
          if (/^[^@\s]+@[^@\s]+\.[^@\s]+$/.test(email.trim())) {
            setNotice(t('resetLinkSent'))
          } else {
            setIsResettingPhone(true)
            setNotice(t('resetCodeSent'))
          }
        }
      } else if (isResetting) {
        const result = await authApi.resetPassword({ identifier: email, token: linkedToken, password, confirmPassword })
        finishPasswordReset(result?.sessionPreserved === true)
      } else if (isRegistering) {
        if (registrationChallenge) {
          await completeRegistration(registrationChallenge.challengeId, registrationCode)
        } else {
          if (firstName.trim().length + lastName.trim().length + 1 > maximumDisplayNameLength) {
            setError(t('registrationNameTooLong'))
            return
          }
          setRegistrationChallenge(await signUp({
            firstName, lastName, dateOfBirth, gender: gender || 'preferNotToSay', contact: email, password,
          }))
          setNow(Date.now())
          setRegistrationCode('')
        }
      } else {
        const response = await signIn({ identifier: email, password })
        if ('twoFactorRequired' in response) setTwoFactorChallenge(response.challenge)
      }
    } catch (requestError) {
      setError(requestError instanceof ApiError ? requestError.message : t('unableAuthenticate'))
    } finally {
      submitRef.current = false
      setIsSubmitting(false)
    }
  }

  const resendCode = async () => {
    if (submitRef.current || !registrationChallenge || Date.parse(registrationChallenge.resendAvailableAtUtc) > Date.now()) return
    submitRef.current = true
    setIsSubmitting(true)
    setError(null)
    setNotice(null)
    try {
      setRegistrationChallenge(await resendRegistration(registrationChallenge.challengeId))
      setRegistrationCode('')
      setNow(Date.now())
      setNotice(t('verificationCodeResent'))
    } catch (reason) { setError(reason instanceof ApiError ? reason.message : t('unableAuthenticate')) }
    finally { submitRef.current = false; setIsSubmitting(false) }
  }

  const switchMode = () => {
    setIsRegistering((current) => !current)
    setError(null)
    setNotice(null)
    setPassword('')
    setRegistrationChallenge(null)
    setRegistrationCode('')
    setTwoFactorChallenge(null)
    setTwoFactorCode('')
    setIsResettingPhone(false)
    setPasswordResetCode('')
  }

  const returnToSignIn = () => {
    setSearchParams({})
    setIsRegistering(false)
    setGoogleLinkCompletion(null)
    if (googleRegistrationCode) setGender('preferNotToSay')
    setGoogleRegistrationCode(null)
    setError(null)
    setNotice(null)
    setPassword('')
    setConfirmPassword('')
    setRegistrationChallenge(null)
    setRegistrationCode('')
    setTwoFactorChallenge(null)
    setTwoFactorCode('')
    setIsResettingPhone(false)
    setPasswordResetCode('')
  }

  const fieldClassName = 'login-field px-11'
  const dateOfBirthFields = (isRegistering || googleRegistrationCode) && (
    <fieldset className="flex flex-col gap-2 text-sm font-semibold text-text">
      <legend>{t('dateOfBirth')}</legend>
      <div className="grid grid-cols-3 gap-3">
        <select required aria-label={t('day')} value={birthDay} onChange={(event) => setBirthDay(event.target.value)} className={fieldClassName.replace('px-11', 'px-4')}>
          <option value="">{t('day')}</option>
          {Array.from({ length: 31 }, (_, index) => <option key={index + 1} value={String(index + 1)}>{index + 1}</option>)}
        </select>
        <select required aria-label={t('month')} value={birthMonth} onChange={(event) => setBirthMonth(event.target.value)} className={fieldClassName.replace('px-11', 'px-4')}>
          <option value="">{t('month')}</option>
          {Array.from({ length: 12 }, (_, index) => <option key={index + 1} value={String(index + 1)}>{index + 1}</option>)}
        </select>
        <select required aria-label={t('year')} value={birthYear} onChange={(event) => setBirthYear(event.target.value)} className={fieldClassName.replace('px-11', 'px-4')}>
          <option value="">{t('year')}</option>
          {Array.from({ length: 100 }, (_, index) => new Date().getFullYear() - 13 - index).map((year) => <option key={year} value={String(year)}>{year}</option>)}
        </select>
      </div>
    </fieldset>
  )
  const genderField = (isRegistering || googleRegistrationCode) && (
    <label className="flex flex-col gap-2 text-sm font-semibold text-text">
      {t('gender')}
      <select required value={gender} onChange={(event) => setGender(event.target.value as RegistrationGender | '')} className={fieldClassName.replace('px-11', 'px-4')}>
        {googleRegistrationCode && <option value="" disabled>{t('selectGender')}</option>}
        <option value="female">{t('female')}</option>
        <option value="male">{t('male')}</option>
        <option value="other">{t('otherGender')}</option>
        <option value="preferNotToSay">{t('preferNotToSay')}</option>
      </select>
    </label>
  )

  return (
    <main className="fookbase-login">
      <header className="login-toolbar">
        <Link to="/" className="login-brand">
          <BrandIcon className="login-brand__mark" />
          <span>Fookbase</span>
        </Link>
        <PreferenceControls className="login-toolbar__preferences" />
      </header>
      <div className="login-rail" data-paused={isMarqueePaused}>
        <div className="login-rail__viewport" aria-hidden="true">
          <div ref={marqueeTrack} className="login-rail__track">
            {[0, 1].map(copy => (
              <div ref={copy === 0 ? marqueeGroup : undefined} className="login-rail__group" key={copy}>
                {[0, 1, 2].map(repeat => (
                  <span className="login-rail__phrase" key={repeat}>
                    Fookbase <b>•</b> {t('welcomeBack')} <b>•</b> {t('socialSimplified')} <b>•</b>
                  </span>
                ))}
              </div>
            ))}
          </div>
        </div>
        <button
          type="button"
          className="login-rail__toggle"
          aria-pressed={isMarqueePaused}
          aria-label={t('pauseLoginMarquee')}
          onClick={() => setIsMarqueePaused(paused => !paused)}
        >
          <span aria-hidden="true">{isMarqueePaused ? '▶' : 'Ⅱ'}</span>
        </button>
      </div>
      <div className="login-layout">
        <LoginFightArtwork fallback={
          <Mascot
            directions="/mascots/fox-directions.webp"
            reactions="/mascots/fox-reactions.webp"
            size={152}
            label="Fookbase Fox Mascot"
          />
        } />
        <LoginFormTransition mode={isAccountFlow ? accountMode : isRegistering ? 'register' : 'sign-in'}>
          <form onSubmit={isVerifying ? (event) => event.preventDefault() : submit} className="w-full max-w-lg">
            <div className="mb-5 sm:mb-6">
              <div className="flex items-start justify-between gap-2">
                <div className="min-w-0">
                  <p className="login-eyebrow">{isGoogleLinking || googleRegistrationCode ? t('continueWithGoogle') : isVerifying ? t('emailVerification') : isResetting ? t('resetPassword') : isRequestingReset ? t('accountRecovery') : registrationChallenge ? t('registrationVerification') : isRegistering ? t('joinFookbase') : t('welcomeBack')}</p>
                  <h1 tabIndex={-1} className="login-heading">{googleRegistrationCode ? t('createAccount') : isGoogleLinking ? t('signInSpaceTitle') : isVerifying ? t('verifyEmailTitle') : isResetting ? t('newPasswordTitle') : isRequestingReset ? t('resetPasswordTitle') : registrationChallenge ? t('registrationVerificationTitle') : isRegistering ? t('createSpaceTitle') : t('signInSpaceTitle')}</h1>
                </div>
                <div className="login-mascot">
                  <Mascot
                    directions="/mascots/fox-directions.webp"
                    reactions="/mascots/fox-reactions.webp"
                    size={44}
                    label="Fookbase Mascot"
                  />
                </div>
              </div>
              {!googleRegistrationCode && <p className="mt-2 text-sm leading-6 text-text-muted [overflow-wrap:anywhere]">{isGoogleLinking ? t('confirmGooglePassword').replace('{email}', googleLinkCompletion.email) : isVerifying ? t('verifyEmailDescription') : isResetting ? t('newPasswordDescription') : isRequestingReset ? t('resetPasswordDescription') : registrationChallenge ? t('registrationVerificationDescription') : isRegistering ? t('createSpaceDescription') : t('signInSpaceDescription')}</p>}
            </div>

            {error && <p role="alert" className="login-message login-message--error">{error}</p>}
            {notice && <p role="status" className="login-message">{notice}</p>}

            {twoFactorChallenge ? (
              <div className="flex flex-col gap-5"><label className="flex flex-col gap-2 text-sm font-semibold text-text">{t('verificationCode')}<input required autoFocus disabled={isSubmitting} inputMode="numeric" autoComplete="one-time-code" value={twoFactorCode} onChange={(event) => setTwoFactorCode(event.target.value)} className={fieldClassName} /></label><button type="submit" className="login-action login-action--primary" disabled={isSubmitting || !twoFactorCode.trim()}>{t(isSubmitting ? 'pleaseWait' : 'verifyCode')}</button></div>
            ) : isVerifying ? (
              <div className="rounded-sm border border-border bg-surface-2 p-5 text-sm leading-6 text-text-muted">
                {(!linkedEmail || !linkedToken) && t('invalidVerificationLink')}
                {linkedEmail && linkedToken && verificationState === 'loading' && t('verifyingEmail')}
                {verificationState === 'success' && t('emailVerified')}
                {verificationState === 'error' && t('unableVerifyEmail')}
              </div>
            ) : googleRegistrationCode ? (
              <div className="flex flex-col gap-5">
                {dateOfBirthFields}
                {genderField}
                <button type="submit" disabled={isSubmitting} className="login-action login-action--primary">
                  {t(isSubmitting ? 'pleaseWait' : 'createAccount')}
                </button>
              </div>
            ) : registrationChallenge ? (
              <div className="flex flex-col gap-5">
                <label className="flex flex-col gap-2 text-sm font-semibold text-text">
                  {t('verificationCode')}
                  <input required autoFocus disabled={isSubmitting} inputMode="numeric" autoComplete="one-time-code" maxLength={6} value={registrationCode} onChange={(event) => setRegistrationCode(event.target.value.replace(/\D/g, ''))} placeholder="123456" className={fieldClassName} />
                </label>
                <button disabled={isSubmitting || registrationExpired || registrationCode.length !== 6} className="login-action login-action--primary">
                  {isSubmitting ? t('pleaseWait') : t('verifyAndCreateAccount')}
                </button>
                {registrationExpired && <p role="status" className="text-sm text-danger">{t('verificationCodeExpired')}</p>}
                <button type="button" disabled={isSubmitting || resendSeconds > 0} onClick={() => void resendCode()} className="login-action">
                  {resendSeconds > 0 ? t('resendCodeCountdown').replace('{seconds}', String(resendSeconds)) : t('resendCode')}
                </button>
                <button type="button" disabled={isSubmitting} onClick={() => { setRegistrationChallenge(null); setRegistrationCode(''); setError(null); setNotice(null) }} className="login-text-action">
                  {t('editRegistrationDetails')}
                </button>
              </div>
            ) : (
              <>
                <div className="flex flex-col gap-4 sm:gap-5">
                  {isRegistering && <>
                    <div className="grid grid-cols-2 gap-3">
                      <label className="flex flex-col gap-2 text-sm font-semibold text-text">{t('lastName')}<input required maxLength={maximumDisplayNameLength} autoComplete="family-name" value={lastName} onChange={(event) => setLastName(event.target.value)} className={fieldClassName.replace('px-11', 'px-4')} /></label>
                      <label className="flex flex-col gap-2 text-sm font-semibold text-text">{t('firstName')}<input required maxLength={maximumDisplayNameLength} autoComplete="given-name" value={firstName} onChange={(event) => setFirstName(event.target.value)} className={fieldClassName.replace('px-11', 'px-4')} /></label>
                    </div>
                    {dateOfBirthFields}
                    {genderField}
                  </>}

                  <label className="flex flex-col gap-2 text-sm font-semibold text-text">
                    {isResetting ? t('emailAddress') : isRegistering || isRequestingReset || isGoogleLinking ? t('mobileOrEmail') : t('loginIdentifier')}
                    <span className="relative block">
                      <span className="pointer-events-none absolute left-4 top-1/2 -translate-y-1/2 text-text-light">@</span>
                      <input required readOnly={(isResetting && Boolean(linkedEmail)) || isGoogleLinking || isPhoneResetting} autoComplete={isRegistering ? 'email' : 'username'} type={isResetting ? 'email' : 'text'} value={email} onChange={(event) => setEmail(event.target.value)} placeholder={isRegistering || isAccountFlow || isGoogleLinking ? t('mobileOrEmailPlaceholder') : t('loginIdentifier')} className={fieldClassName} />
                    </span>
                  </label>

                  {(!isRequestingReset || isPhoneResetting) && (
                    <label className="flex flex-col gap-2 text-sm font-semibold text-text">
                      {t('password')}
                      <span className="relative block">
                        <span className="pointer-events-none absolute left-4 top-1/2 -translate-y-1/2 text-text-light">⌁</span>
                        <input required minLength={isRegistering || isResetting ? 8 : undefined} autoComplete={isRegistering || isResetting ? 'new-password' : 'current-password'} type={isPasswordVisible ? 'text' : 'password'} value={password} onChange={(event) => setPassword(event.target.value)} placeholder={isRegistering || isResetting ? t('passwordAtLeastEight') : t('yourPassword')} className={`${fieldClassName} pr-16`} />
                        <button type="button" onClick={() => setIsPasswordVisible((current) => !current)} className="absolute right-1.5 top-1/2 min-h-9 -translate-y-1/2 rounded-sm px-2 text-xs font-bold text-text-muted hover:bg-surface-2 hover:text-text" aria-label={isPasswordVisible ? t('hidePassword') : t('showPassword')}>{isPasswordVisible ? t('hide') : t('show')}</button>
                      </span>
                    </label>
                  )}

                  {isPhoneResetting && (
                    <label className="flex flex-col gap-2 text-sm font-semibold text-text">
                      {t('verificationCode')}
                      <input required inputMode="numeric" autoComplete="one-time-code" maxLength={6} value={passwordResetCode} onChange={(event) => setPasswordResetCode(event.target.value.replace(/\D/g, ''))} placeholder="123456" className={fieldClassName} />
                    </label>
                  )}

                  {(isResetting || isPhoneResetting) && (
                    <label className="flex flex-col gap-2 text-sm font-semibold text-text">
                      {t('confirmPassword')}
                      <input required minLength={8} autoComplete="new-password" type="password" value={confirmPassword} onChange={(event) => setConfirmPassword(event.target.value)} placeholder={t('repeatPassword')} className={fieldClassName} />
                    </label>
                  )}
                </div>

                {isRegistering && <p className="mt-4 text-xs leading-5 text-text-light">{t('respectfulUse')}</p>}

                <button disabled={isSubmitting || isCompletingGoogle} className="login-action login-action--primary mt-5">
                  {(isSubmitting || isCompletingGoogle) && <span className="h-4 w-4 animate-spin rounded-full border-2 border-current/30 border-t-current" />}
                  {isSubmitting || isCompletingGoogle ? t('pleaseWait') : isGoogleLinking ? t('continueWithGoogle') : isPhoneResetting || isResetting ? t('resetPasswordAction') : isRequestingReset ? t('sendResetLink') : isRegistering ? t('createAccount') : t('signIn')}
                </button>
              </>
            )}

            {twoFactorChallenge || googleRegistrationCode || isVerifying || isRequestingReset || isResetting ? (
              <button type="button" disabled={isSubmitting} onClick={returnToSignIn} className="login-action mt-5">{t('backToSignIn')}</button>
            ) : (
              <>
                {!isRegistering && !isGoogleLinking && <button type="button" disabled={isSubmitting} onClick={() => setSearchParams({ mode: 'forgot' })} className="login-text-action mt-3">{t('forgotPassword')}</button>}
                {!isRegistering && !isGoogleLinking && googleEnabled && <>
                  <div className="login-divider">{t('or')}</div>
                  {isEmbeddedBrowser ? <p className="rounded-sm border border-border bg-surface-2 px-4 py-3 text-sm leading-5 text-text-muted">{t('openExternalBrowserGoogle')}</p> : <button type="button" onClick={startGoogleSignIn} className="login-action"><span className="text-base text-[#245bb6]" aria-hidden="true">G</span>{t('continueWithGoogle')}</button>}
                </>}
                {!isGoogleLinking && (
                  <button type="button" disabled={isSubmitting} onClick={switchMode} className="login-action mt-3">
                    {isRegistering ? t('alreadyHaveAccount') : t('createNewAccount')}
                  </button>
                )}
              </>
            )}
          </form>
        </LoginFormTransition>
      </div>
      <footer className="login-ribbon-frame" aria-hidden="true"><LoginCatEarRibbon /></footer>
    </main>
  )
}
