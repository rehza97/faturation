import { createContext } from 'react'
import type { Admin, LoginCredentials } from '@/types/user'

export interface AuthContextType {
  user: Admin | null
  loading: boolean
  /** Resolves to an mfa token when a second factor is needed, otherwise null once signed in. */
  login: (c: LoginCredentials) => Promise<string | null>
  completeMfa: (mfaToken: string, code: string) => Promise<void>
  refreshUser: () => Promise<void>
  logout: () => void
  isAuthenticated: boolean
}
export const AuthContext = createContext<AuthContextType | undefined>(undefined)
