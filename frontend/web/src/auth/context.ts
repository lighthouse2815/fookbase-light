import { createContext } from 'react'
import type { ChangePasswordDetails, Credentials, GoogleRegistrationDetails, LoginResponse, RegistrationChallenge, RegistrationDetails } from '../api/auth'
import type { AuthSession } from './session'

export interface AuthContextValue {
  session: AuthSession | null
  signIn: (credentials: Credentials) => Promise<LoginResponse>
  completeGoogleSignIn: (code: string, registration?: GoogleRegistrationDetails) => Promise<LoginResponse>
  linkGoogleSignIn: (code: string, password: string) => Promise<LoginResponse>
  completeTwoFactor: (challenge: string, code: string) => Promise<void>
  signUp: (contact: string) => Promise<RegistrationChallenge>
  completeRegistration: (challengeId: string, code: string, details: RegistrationDetails) => Promise<void>
  resendRegistration: (challengeId: string) => Promise<RegistrationChallenge>
  changePassword: (details: ChangePasswordDetails) => Promise<void>
  signOut: () => Promise<void>
}

export const AuthContext = createContext<AuthContextValue | null>(null)
