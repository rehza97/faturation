import { Navigate } from 'react-router-dom'
import type { ReactNode } from 'react'
import { useAuth } from '@/features/auth/hooks/useAuth'

export function ProtectedRoute({ children }: { children: ReactNode }) {
  const { loading, isAuthenticated } = useAuth()
  if (loading) return <div className="p-8 text-muted-foreground">Chargement...</div>
  return isAuthenticated ? <>{children}</> : <Navigate to="/login" replace />
}
