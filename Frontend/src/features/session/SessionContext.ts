import { createContext, useContext } from 'react'

export type Session = { userId: number; displayName: string; roles: string[]; requiresPasswordChange: boolean }

export const SessionContext = createContext<{
  session: Session | null | undefined
  refresh: () => Promise<Session | null>
} | null>(null)

export function useSession() {
  const context = useContext(SessionContext)
  if (!context) throw new Error('Missing session provider')
  return context
}
