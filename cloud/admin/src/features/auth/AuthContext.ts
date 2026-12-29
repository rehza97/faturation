import { createContext } from 'react'
import type { Admin, LoginCredentials, TokenResponse } from '@/types/user'

export interface AuthContextType {
  user: Admin | null
  loading: boolean
  /** Resolves to an mfa token when a second factor is needed, otherwise null once signed in. */
  login: (c: LoginCredentials) => Promise<string | null>
  completeMfa: (mfaToken: string, code: string) => Promise<void>
  /** Goes on with a session the server just gave (first account, new password). */
  enter: (r: TokenResponse) => void
  refreshUser: () => Promise<void>
  logout: () => void
  isAuthenticated: boolean
}
export const AuthContext = createContext<AuthContextType | undefined>(undefined)
