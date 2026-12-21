import { createContext, useContext, type ReactNode } from 'react'
import { useQuery, useQueryClient } from '@tanstack/react-query'
import { api, ApiError } from '../api/client'
import type { Me } from '../api/types'

type AuthState = {
  me: Me | null
  isLoading: boolean
  login: (email: string, password: string) => Promise<void>
  logout: () => Promise<void>
  can: (permission: string) => boolean
}

const AuthContext = createContext<AuthState | null>(null)

async function fetchMe(): Promise<Me | null> {
  try {
    return await api<Me>('/api/v1/me')
  } catch (error) {
    if (error instanceof ApiError && error.status === 401) return null
    throw error
  }
}

export function AuthProvider({ children }: { children: ReactNode }) {
  const queryClient = useQueryClient()
  const { data, isLoading } = useQuery({ queryKey: ['me'], queryFn: fetchMe, staleTime: 5 * 60_000 })
  const me = data ?? null

  const value: AuthState = {
    me,
    isLoading,
    async login(email, password) {
      await api('/api/auth/login?useCookies=true', 'POST', { email, password })
      // Drop the previous user's cached data, but keep the 'me' query itself: the provider is
      // subscribed to it, and clear() would detach that subscription so the page never updates.
      queryClient.removeQueries({ predicate: (q) => q.queryKey[0] !== 'me' })
      queryClient.setQueryData(['me'], await fetchMe())
    },
    async logout() {
      await api('/api/auth/logout', 'POST')
      queryClient.removeQueries({ predicate: (q) => q.queryKey[0] !== 'me' })
      queryClient.setQueryData(['me'], null)
    },
    can: (permission) => Boolean(me?.permissions[permission]),
  }

  return <AuthContext.Provider value={value}>{children}</AuthContext.Provider>
}

export function useAuth(): AuthState {
  const value = useContext(AuthContext)
  if (!value) throw new Error('useAuth must be used inside AuthProvider')
  return value
}
