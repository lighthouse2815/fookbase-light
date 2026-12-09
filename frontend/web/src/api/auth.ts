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
  password: string
}

export type GoogleRegistrationDetails = Pick<RegistrationDetails, 'dateOfBirth' | 'gender'>

export interface RegistrationChallenge {
  challengeId: string
  expiresAtUtc: string
  resendAvailableAtUtc: string
}

export interface ContactChangeChallenge {
  otpId: string
  verificationChannel: 'email' | 'sms'
  expiresAtUtc: string
}

export interface ContactChangeGrant {
  token: string
  expiresAtUtc: string
}

type AccountContactField = 'email' | 'phone'

export interface ChangePasswordDetails {
  currentPassword: string
  newPassword: string
  confirmPassword: string
}

export interface ResetPasswordDetails {
  identifier: string
  token: string
  password: string
  confirmPassword: string
}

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
  startRegistration: (contact: string) =>
    apiRequest<RegistrationChallenge>('/api/auth/registration/start', {
      method: 'POST',
      ...jsonBody({ contact }),
    }),
  resendRegistration: (challengeId: string) =>
    apiRequest<RegistrationChallenge>('/api/auth/registration/resend', {
      method: 'POST',
      ...jsonBody({ challengeId }),
    }),
  verifyRegistration: (challengeId: string, code: string, details: RegistrationDetails) =>
    apiRequest<AuthenticationResponse>('/api/auth/registration/verify', {
      method: 'POST',
      ...jsonBody({ challengeId, code, ...details }),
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
  verifyPasswordResetCode: (identifier: string, code: string) =>
    apiRequest<{ token: string }>('/api/auth/password/verify-code', {
      method: 'POST',
      ...jsonBody({ identifier, code }),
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
  startContactChange: (field: AccountContactField, contact: string, token?: string) =>
    apiRequest<ContactChangeChallenge>(`/api/auth/account/${field}/change`, {
      method: 'POST',
      ...jsonBody(field === 'email' ? { email: contact, token } : { phoneNumber: contact, token }),
    }),
  startContactRemoval: (field: AccountContactField) =>
    apiRequest<ContactChangeChallenge>(`/api/auth/account/${field}/remove`, { method: 'POST' }),
  startCurrentContactVerification: (field: AccountContactField) =>
    apiRequest<ContactChangeChallenge>(`/api/auth/account/${field}/change/verify-current/start`, { method: 'POST' }),
  verifyCurrentContact: (field: AccountContactField, otpId: string, code: string) =>
    apiRequest<ContactChangeGrant>(`/api/auth/account/${field}/change/verify-current`, { method: 'POST', ...jsonBody({ otpId, code }) }),
  confirmContactChange: (field: AccountContactField, otpId: string, code: string, token?: string) =>
    apiRequest<AuthenticatedUser>(`/api/auth/account/${field}/change/confirm`, { method: 'POST', ...jsonBody({ otpId, code, token }) }),
  sessions: () => apiRequest<AuthSessionInfo[]>('/api/auth/sessions'),
  revokeSession: (sessionId: string) => apiRequest<void>(`/api/auth/sessions/${sessionId}`, { method: 'DELETE' }),
  revokeOtherSessions: () => apiRequest<void>('/api/auth/sessions/revoke-others', { method: 'POST' }),
  security: (init?: RequestInit) => apiRequest<SecurityState>('/api/auth/security', init),
  setupTwoFactor: () => apiRequest<TwoFactorSetup>('/api/auth/2fa/setup', { method: 'POST' }),
  enableTwoFactor: (code: string) => apiRequest<RecoveryCodes>('/api/auth/2fa/enable', { method: 'POST', ...jsonBody({ code }) }),
  regenerateRecoveryCodes: () => apiRequest<RecoveryCodes>('/api/auth/2fa/recovery-codes/regenerate', { method: 'POST' }),
}
