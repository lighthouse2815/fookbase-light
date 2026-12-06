import { useEffect, useRef, useState, type FormEvent } from 'react'
import { ApiError, apiBaseUrl, authApi, saveSession, type AuthSession } from './api'
import { attachBrandIconHover } from '../../shared/brandIconHover.mts'
import './login.css'

const fookbaseUrl = import.meta.env.VITE_WEB_URL ?? 'http://localhost:5173'

export default function LoginPage({ onSession }: { onSession: (session: AuthSession) => void }) {
  const [googleCallback, setGoogleCallback] = useState(() => {
    const query = new URLSearchParams(window.location.search)
    const code = query.get('code')
    return query.get('provider') === 'google' && code
      ? { code, mode: query.get('mode'), email: query.get('email') ?? '' }
      : null
  })
  const googleLink = googleCallback?.mode === 'link' ? googleCallback : null
  const googleRegistration = googleCallback?.mode === 'register' ? googleCallback : null
  const [completingGoogle, setCompletingGoogle] = useState(
    () => Boolean(googleCallback && !googleLink && !googleRegistration))
  const googleExchange = useRef<ReturnType<typeof authApi.completeGoogle> | null>(null)
  const [identifier, setIdentifier] = useState(googleLink?.email ?? '')
  const [password, setPassword] = useState('')
  const [showPassword, setShowPassword] = useState(false)
  const [dateOfBirth, setDateOfBirth] = useState('')
  const [gender, setGender] = useState('')
  const [error, setError] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)
  const [challenge, setChallenge] = useState<string | null>(null)
  const [code, setCode] = useState('')
  const [googleEnabled, setGoogleEnabled] = useState(false)
  const isEmbeddedBrowser = /\b(Zalo|FBAN|FBAV|Messenger)\b/i.test(navigator.userAgent)
  const isPending = busy || completingGoogle

  useEffect(() => {
    let active = true
    void authApi.providers().then((providers) => {
      if (active) setGoogleEnabled(providers.google)
    }).catch(() => {
      if (active) setGoogleEnabled(false)
    })
    return () => { active = false }
  }, [])

  useEffect(() => {
    if (!googleCallback) return
    if (window.location.search) {
      window.history.replaceState({}, document.title, window.location.pathname)
    }
    if (googleCallback.mode === 'link' || googleCallback.mode === 'register') return

    let active = true
    googleExchange.current ??= authApi.completeGoogle(googleCallback.code)
    void googleExchange.current.then((result) => {
      if (!active) return
      if ('twoFactorRequired' in result) {
        setChallenge(result.challenge)
      } else {
        saveSession(result)
        onSession(result)
      }
    }).catch((reason: unknown) => {
      if (active) setError(reason instanceof ApiError ? reason.message : 'Không thể hoàn tất đăng nhập Google.')
    }).finally(() => {
      if (active) {
        setGoogleCallback(null)
        setCompletingGoogle(false)
      }
    })
    return () => { active = false }
  }, [googleCallback, onSession])

  const submit = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault()
    if (isPending) return
    setBusy(true)
    setError(null)
    try {
      const result = challenge
        ? await authApi.verifyTwoFactor(challenge, code.trim())
        : googleRegistration
          ? await authApi.completeGoogle(googleRegistration.code, { dateOfBirth, gender })
          : googleLink
            ? await authApi.linkGoogle(googleLink.code, password)
            : await authApi.login(identifier.trim(), password)
      if ('twoFactorRequired' in result) {
        setGoogleCallback(null)
        setPassword('')
        setChallenge(result.challenge)
      } else {
        saveSession(result)
        onSession(result)
      }
    } catch (reason) {
      setError(reason instanceof ApiError ? reason.message
        : challenge ? 'Không thể xác minh mã.' : 'Không thể đăng nhập.')
    } finally {
      setBusy(false)
    }
  }

  const backToSignIn = () => {
    setGoogleCallback(null)
    setChallenge(null)
    setCode('')
    setPassword('')
    setShowPassword(false)
    setDateOfBirth('')
    setGender('')
    setError(null)
  }

  const heading = challenge ? 'Xác thực hai bước'
    : googleRegistration ? 'Tạo tài khoản'
    : googleLink ? 'Liên kết Google' : 'Đăng nhập'
  const description = challenge ? 'Nhập mã từ ứng dụng xác thực hoặc mã khôi phục.'
    : googleRegistration ? 'Bổ sung ngày sinh và giới tính để hoàn tất đăng ký.'
    : googleLink ? `Xác nhận mật khẩu Fookbase cho ${googleLink.email}.`
    : 'Dùng tài khoản Fookbase để tiếp tục nhắn tin trên Zola Light.'
  const action = challenge ? 'Xác minh'
    : googleRegistration ? 'Tạo tài khoản'
    : googleLink ? 'Tiếp tục với Google' : 'Đăng nhập'
  const isSignIn = !challenge && !googleRegistration && !googleLink

  return (
    <main className="zola-login">
      <header className="zola-login__toolbar">
        <span className="zola-login__brand"><img ref={attachBrandIconHover} className="zola-brand-mark" draggable={false} src={`${import.meta.env.BASE_URL}logo-head.svg`} alt="" />Zola Light</span>
        <a className="zola-login__back" href={fookbaseUrl}>← Quay lại Fookbase</a>
      </header>

      <div className="zola-login__layout">
        <div className="zola-login__art" aria-hidden="true">
          <div className="zola-login__chat-window">
            <div className="zola-login__chat-header"><i /><i /><i /></div>
            <div className="zola-login__chat-thread">
              <div className="zola-login__bubble zola-login__bubble--received"><i /><i /></div>
              <div className="zola-login__bubble zola-login__bubble--sent"><i /><i /></div>
              <div className="zola-login__bubble zola-login__bubble--typing"><i /><i /><i /></div>
            </div>
          </div>
          <div className="zola-login__wordmark"><span>ZO</span><span>LA</span></div>
        </div>

        <form className="zola-login__form" onSubmit={submit} aria-labelledby="zola-login-heading" aria-busy={isPending}>
          <div className="zola-login__intro">
            <h1 id="zola-login-heading">{heading}</h1>
            <p>{description}</p>
          </div>
          {error && <p className="zola-login__error" role="alert">{error}</p>}
          <fieldset disabled={isPending}>
            {challenge ? (
              <label>
                Mã xác thực
                <input autoComplete="one-time-code" autoCapitalize="none" value={code}
                  onChange={(event) => setCode(event.target.value)} required />
              </label>
            ) : googleRegistration ? (
              <>
                <label>
                  Ngày sinh
                  <input type="date" autoComplete="bday" value={dateOfBirth}
                    onChange={(event) => setDateOfBirth(event.target.value)} required />
                </label>
                <label>
                  Giới tính
                  <select value={gender} onChange={(event) => setGender(event.target.value)} required>
                    <option value="" disabled>Chọn giới tính</option>
                    <option value="female">Nữ</option>
                    <option value="male">Nam</option>
                    <option value="other">Khác</option>
                    <option value="preferNotToSay">Không muốn tiết lộ</option>
                  </select>
                </label>
              </>
            ) : (
              <>
                <label>
                  {googleLink ? 'Email' : 'Tên người dùng, email hoặc số điện thoại'}
                  <input autoComplete="username" autoCapitalize="none" spellCheck={false}
                    placeholder={googleLink ? undefined : 'Nhập thông tin đăng nhập'} value={identifier}
                    onChange={(event) => setIdentifier(event.target.value)} readOnly={Boolean(googleLink)} required />
                </label>
                <div className="zola-login__password">
                  <label htmlFor="zola-login-password">Mật khẩu</label>
                  <div className="zola-login__password-field">
                    <input id="zola-login-password" autoComplete="current-password" type={showPassword ? 'text' : 'password'}
                      value={password} onChange={(event) => setPassword(event.target.value)} required />
                    <button type="button" onClick={() => setShowPassword((visible) => !visible)}
                      aria-label={showPassword ? 'Ẩn mật khẩu' : 'Hiện mật khẩu'}>
                      {showPassword ? 'Ẩn' : 'Hiện'}
                    </button>
                  </div>
                </div>
              </>
            )}
            <button type="submit" className="zola-login__action zola-login__action--primary" disabled={Boolean(challenge && !code.trim())}>
              {isPending ? 'Đang xử lý…' : action}
            </button>
            {isSignIn ? (
              <>
                <a className="zola-login__text-link" href={`${fookbaseUrl.replace(/\/$/, '')}/login?mode=forgot`}>Quên mật khẩu?</a>
                {googleEnabled && <>
                  <div className="zola-login__divider">Hoặc</div>
                  {isEmbeddedBrowser ? <p className="zola-login__notice">Mở Zola Light bằng Chrome hoặc Safari để đăng nhập Google.</p> : (
                    <button type="button" className="zola-login__action"
                      onClick={() => window.location.assign(`${apiBaseUrl}/api/auth/google/start?client=zola-light`)}>
                      <span aria-hidden="true" className="zola-login__google-mark">G</span>Tiếp tục với Google
                    </button>
                  )}
                </>}
              </>
            ) : <button type="button" className="zola-login__action" onClick={backToSignIn}>Quay lại đăng nhập</button>}
          </fieldset>
        </form>
      </div>
    </main>
  )
}
