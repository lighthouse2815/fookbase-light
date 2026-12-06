import { useState, type FormEvent } from 'react'
import { ArrowRight, ShieldCheck } from 'lucide-react'
import { attachBrandIconHover } from '../../shared/brandIconHover.mts'
import type { TwoFactorChallenge } from './api/auth'
import { ApiError } from './api/client'
import { PreferenceControls, usePreferences } from './preferences'

export default function LoginPage({ onSignIn, onVerifyTwoFactor }: {
  onSignIn: (identifier: string, password: string) => Promise<TwoFactorChallenge | null>
  onVerifyTwoFactor: (challenge: string, code: string) => Promise<void>
}) {
  const { t } = usePreferences()
  const [identifier, setIdentifier] = useState('')
  const [password, setPassword] = useState('')
  const [challenge, setChallenge] = useState<TwoFactorChallenge | null>(null)
  const [code, setCode] = useState('')
  const [error, setError] = useState<string | null>(null)
  const [isSubmitting, setIsSubmitting] = useState(false)

  const submit = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault()
    if (isSubmitting) return
    setError(null)
    setIsSubmitting(true)
    try {
      if (challenge) {
        if (Date.parse(challenge.expiresAtUtc) <= Date.now()) {
          setChallenge(null)
          setCode('')
          setError(t('twoFactorExpired'))
          return
        }
        await onVerifyTwoFactor(challenge.challenge, code.trim())
      } else {
        const next = await onSignIn(identifier.trim(), password)
        if (next) {
          setPassword('')
          setChallenge(next)
        }
      }
    } catch (requestError) {
      setError(requestError instanceof ApiError ? requestError.message : t('unableSignIn'))
    } finally {
      setIsSubmitting(false)
    }
  }

  return (
    <main className="relative flex min-h-screen items-center justify-center bg-bg px-4 py-20 sm:px-6">
      <div className="absolute right-5 top-5 z-10"><PreferenceControls /></div>
      <div className="grid w-full max-w-4xl overflow-hidden rounded-2xl border border-border bg-surface shadow-2xl md:grid-cols-[.9fr_1fr]">
        <section className="login-brand-panel hidden flex-col justify-between gap-16 border-r border-border p-9 md:flex">
          <div className="flex items-center gap-3"><img ref={attachBrandIconHover} className="brand-mark" draggable={false} src={`${import.meta.env.BASE_URL}logo-head.svg`} alt="" /><span className="brand-name">fookbase<span>.</span></span></div>
          <div>
            <ShieldCheck size={29} className="mb-3 text-primary-light" aria-hidden="true" />
            <h2 className="font-heading text-3xl font-extrabold leading-tight text-text">{t('adminCenter')}</h2>
            <p className="mt-3 max-w-xs text-sm leading-6 text-text-muted">{t('protectedWorkspace')}</p>
          </div>
        </section>
        <section className="p-5 sm:p-8 md:p-9" aria-labelledby="admin-login-title">
          <div className="mb-6 flex items-center gap-3 md:hidden"><img ref={attachBrandIconHover} className="brand-mark" draggable={false} src={`${import.meta.env.BASE_URL}logo-head.svg`} alt="" /><span className="brand-name">fookbase<span>.</span></span></div>
          <h1 id="admin-login-title" className="font-heading text-2xl font-extrabold text-text sm:text-3xl">{t(challenge ? 'twoFactor' : 'adminSignIn')}</h1>
          <p className="mt-2 text-sm text-text-muted">{t(challenge ? 'twoFactorSignInHint' : 'adminRoleHint')}</p>
          <form className="mt-7 space-y-5" onSubmit={submit}>
            {challenge ? <label className="block text-sm font-semibold text-text">
              {t('twoFactorCode')}
              <input required autoComplete="one-time-code" autoCapitalize="none" spellCheck={false} value={code} disabled={isSubmitting}
                onChange={(event) => setCode(event.target.value)} className="mt-2 w-full rounded-lg border border-border bg-bg px-3.5 py-3 text-text focus:border-primary-light" />
            </label> : <>
              <label className="block text-sm font-semibold text-text">{t('loginIdentifier')}<input required autoComplete="username" type="text" value={identifier} disabled={isSubmitting} onChange={(event) => setIdentifier(event.target.value)} className="mt-2 w-full rounded-lg border border-border bg-bg px-3.5 py-3 text-text focus:border-primary-light" placeholder="admin@example.com" /></label>
              <label className="block text-sm font-semibold text-text">{t('password')}<input required autoComplete="current-password" type="password" value={password} disabled={isSubmitting} onChange={(event) => setPassword(event.target.value)} className="mt-2 w-full rounded-lg border border-border bg-bg px-3.5 py-3 text-text focus:border-primary-light" placeholder={t('yourPassword')} /></label>
            </>}
            {error && <p role="alert" className="rounded-xl border border-danger/40 bg-danger/10 px-4 py-3 text-sm text-danger">{error}</p>}
            <button disabled={isSubmitting || (challenge !== null && !code.trim())} className="flex w-full items-center justify-center gap-2 rounded-lg bg-primary-dark px-4 py-3 font-bold text-white hover:brightness-110 disabled:opacity-60">
              {t(isSubmitting ? 'signingIn' : challenge ? 'verifyTwoFactor' : 'signIn')}<ArrowRight size={17} aria-hidden="true" />
            </button>
            {challenge && <button type="button" disabled={isSubmitting} className="w-full text-sm font-semibold text-text-muted underline"
              onClick={() => { setChallenge(null); setCode(''); setError(null) }}>{t('backToSignIn')}</button>}
          </form>
        </section>
      </div>
    </main>
  )
}
