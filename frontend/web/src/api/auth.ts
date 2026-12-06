import { apiRequest } from './client'

export interface AuthenticatedUser {
  id: string
  email: string | null
  phoneNumber: string | null
  username: string
  emailConfirmed: boolean
  phoneNumberConfirmed: boolean
  roles: string[]
}

export interface AuthenticationResponse {
  user: AuthenticatedUser
  accessToken: string
  accessTokenExpiresAt: string
  refreshToken?: string
  refreshTokenExpiresAt: string
}

export interface TwoFactorChallengeResponse { twoFactorRequired: true; challenge: string; expiresAtUtc: string }
export type LoginResponse = AuthenticationResponse | TwoFactorChallengeResponse
export interface ExternalProviders { google: boolean }
export interface GoogleCompletionRequest { code: string; client: 'web'; dateOfBirth?: string; gender?: RegistrationGender }
export interface GoogleLinkRequest extends GoogleCompletionRequest { password: string }
export interface AuthSessionInfo { sessionId: string; device: string | null; createdAtUtc: string; lastSeenAtUtc: string; expiresAtUtc: string; isCurrent: boolean }
export interface SecurityState {
  twoFactorEnabled: boolean
  recoveryCodesRemaining: number
  activeSessionCount: number
  hasPassword?: boolean
}
export interface TwoFactorSetup { sharedKey: string; otpauthUri: string }
export interface RecoveryCodes { recoveryCodes: string[] }

export interface Credentials {
  identifier: string
  password: string
}

export type RegistrationGender = 'female' | 'male' | 'other' | 'preferNotToSay'

export interface RegistrationDetails {
  firstName: string
  lastName: string
  dateOfBirth: string
  gender: RegistrationGender
  contact: string
  password: string
}

export type GoogleRegistrationDetails = Pick<RegistrationDetails, 'dateOfBirth' | 'gender'>

export interface RegistrationChallenge {
  challengeId: string
  expiresAtUtc: string
  resendAvailableAtUtc: string
}

export interface ContactChangeChallenge {
  challengeId: string
  verificationChannel: 'email' | 'sms'
  requiresCurrentVerification: boolean
  expiresAtUtc: string
}

export interface ChangePasswordDetails {
  currentPassword: string
  newPassword: string
  confirmPassword: string
}

export interface EmailResetPasswordDetails {
  identifier: string
  token: string
  password: string
  confirmPassword: string
}

export interface PhoneResetPasswordDetails {
  identifier: string
  code: string
  password: string
  confirmPassword: string
}

export type ResetPasswordDetails = EmailResetPasswordDetails | PhoneResetPasswordDetails

interface PasswordResetResponse { sessionPreserved: boolean }

const jsonBody = (value: unknown) => ({ body: JSON.stringify(value) })

export const authApi = {
  providers: () => apiRequest<ExternalProviders>('/api/auth/providers'),
  completeGoogle: (code: string, registration?: GoogleRegistrationDetails) =>
    apiRequest<LoginResponse>('/api/auth/google/exchange', {
      method: 'POST',
      ...jsonBody({ code, client: 'web', ...registration } satisfies GoogleCompletionRequest),
    }),
  linkGoogle: (code: string, password: string) =>
    apiRequest<LoginResponse>('/api/auth/google/link', {
      method: 'POST',
      ...jsonBody({ code, password, client: 'web' } satisfies GoogleLinkRequest),
    }),
  startRegistration: (details: RegistrationDetails) =>
    apiRequest<RegistrationChallenge>('/api/auth/registration/start', {
      method: 'POST',
      ...jsonBody(details),
    }),
  resendRegistration: (challengeId: string) =>
    apiRequest<RegistrationChallenge>('/api/auth/registration/resend', {
      method: 'POST',
      ...jsonBody({ challengeId }),
    }),
  verifyRegistration: (challengeId: string, code: string) =>
    apiRequest<AuthenticationResponse>('/api/auth/registration/verify', {
      method: 'POST',
      ...jsonBody({ challengeId, code }),
    }),
  login: (credentials: Credentials) =>
    apiRequest<LoginResponse>('/api/auth/login', {
      method: 'POST',
      ...jsonBody(credentials),
    }),
  verifyTwoFactor: (challenge: string, code: string) => apiRequest<AuthenticationResponse>('/api/auth/2fa/verify', { method: 'POST', ...jsonBody({ challenge, code }) }),
  logout: (refreshToken?: string) =>
    apiRequest<void>('/api/auth/logout', {
      method: 'POST',
      ...jsonBody(refreshToken ? { refreshToken } : {}),
    }),
  requestPasswordReset: (identifier: string) =>
    apiRequest<void>('/api/auth/password/forgot', {
      method: 'POST',
      ...jsonBody({ identifier }),
    }),
  resetPassword: (details: ResetPasswordDetails) =>
    apiRequest<PasswordResetResponse | null>('/api/auth/password/reset', {
      method: 'POST',
      ...jsonBody(details),
    }),
  changePassword: (details: ChangePasswordDetails) =>
    apiRequest<AuthenticationResponse>('/api/auth/password/change', {
      method: 'POST',
      ...jsonBody(details),
    }),
  getCurrentUser: (init?: RequestInit) => apiRequest<AuthenticatedUser>('/api/auth/me', init),
  changeUsername: (username: string) =>
    apiRequest<AuthenticatedUser>('/api/auth/account/username', { method: 'PATCH', ...jsonBody({ username }) }),
  startEmailChange: (email: string) =>
    apiRequest<ContactChangeChallenge>('/api/auth/account/email/change', { method: 'POST', ...jsonBody({ email }) }),
  startPhoneChange: (phoneNumber: string) =>
    apiRequest<ContactChangeChallenge>('/api/auth/account/phone/change', { method: 'POST', ...jsonBody({ phoneNumber }) }),
  startContactRemoval: (field: 'email' | 'phone') =>
    apiRequest<ContactChangeChallenge>(`/api/auth/account/${field}/remove`, { method: 'POST' }),
  verifyCurrentContact: (challengeId: string, code: string) =>
    apiRequest<ContactChangeChallenge>(`/api/auth/account/contact-change/${challengeId}/verify-current`, { method: 'POST', ...jsonBody({ code }) }),
  confirmContactChange: (challengeId: string, code: string) =>
    apiRequest<AuthenticatedUser>(`/api/auth/account/contact-change/${challengeId}/confirm`, { method: 'POST', ...jsonBody({ code }) }),
  verifyEmail: (email: string, token: string) =>
    apiRequest<void>('/api/auth/email/verify', {
      method: 'POST',
      ...jsonBody({ email, token }),
    }),
  resendEmailVerification: () =>
    apiRequest<void>('/api/auth/email/verification', { method: 'POST' }),
  sessions: () => apiRequest<AuthSessionInfo[]>('/api/auth/sessions'),
  revokeSession: (sessionId: string) => apiRequest<void>(`/api/auth/sessions/${sessionId}`, { method: 'DELETE' }),
  revokeOtherSessions: () => apiRequest<void>('/api/auth/sessions/revoke-others', { method: 'POST' }),
  security: (init?: RequestInit) => apiRequest<SecurityState>('/api/auth/security', init),
  setupTwoFactor: () => apiRequest<TwoFactorSetup>('/api/auth/2fa/setup', { method: 'POST' }),
  enableTwoFactor: (code: string) => apiRequest<RecoveryCodes>('/api/auth/2fa/enable', { method: 'POST', ...jsonBody({ code }) }),
  regenerateRecoveryCodes: () => apiRequest<RecoveryCodes>('/api/auth/2fa/recovery-codes/regenerate', { method: 'POST' }),
}
