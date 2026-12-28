import { createContext, useCallback, useContext, useEffect, useMemo, useState, type ReactNode } from 'react'
import { api, getToken, post, setToken, setUnauthorizedHandler } from '../api/client'
import type { AuthResponse, User, UserRole } from '../api/types'

interface AuthState {
  user: User | null
  loading: boolean
  login: (email: string, password: string) => Promise<void>
  logout: () => Promise<void>
  can: (permission: Permission) => boolean
}

// Mirrors the API authorization policies. The API is the real gate; this only hides buttons users cannot use.
export type Permission = 'manageShipments' | 'approveRecovery' | 'simulate' | 'manageNetwork' | 'manageOrganization'
const permissions: Record<Permission, UserRole[]> = {
  manageShipments: ['SuperAdmin', 'OrganizationAdmin', 'LogisticsManager', 'Dispatcher'],
  approveRecovery: ['SuperAdmin', 'OrganizationAdmin', 'LogisticsManager', 'Dispatcher'],
  simulate: ['SuperAdmin', 'OrganizationAdmin', 'LogisticsManager'],
  manageNetwork: ['SuperAdmin', 'OrganizationAdmin'],
  manageOrganization: ['SuperAdmin', 'OrganizationAdmin'],
}

const AuthContext = createContext<AuthState | null>(null)

export function AuthProvider({ children }: { children: ReactNode }) {
  const [user, setUser] = useState<User | null>(null)
  const [loading, setLoading] = useState(true)

  useEffect(() => {
    setUnauthorizedHandler(() => setUser(null))
    if (!getToken()) {
      setLoading(false)
      return
    }
    api<User>('/api/auth/me')
      .then(setUser)
      .catch(() => setToken(null))
      .finally(() => setLoading(false))
  }, [])

  const login = useCallback(async (email: string, password: string) => {
    const res = await post<AuthResponse>('/api/auth/login', { email, password })
    setToken(res.token)
    setUser(res.user)
  }, [])

  const logout = useCallback(async () => {
    try {
      await post('/api/auth/logout')
    } catch {
      /* token may already be invalid */
    }
    setToken(null)
    setUser(null)
  }, [])

  const can = useCallback((p: Permission) => !!user && permissions[p].includes(user.role), [user])

  const value = useMemo(() => ({ user, loading, login, logout, can }), [user, loading, login, logout, can])
  return <AuthContext.Provider value={value}>{children}</AuthContext.Provider>
}

// eslint-disable-next-line react-refresh/only-export-components
export function useAuth() {
  const ctx = useContext(AuthContext)
  if (!ctx) throw new Error('useAuth must be used inside AuthProvider')
  return ctx
}
