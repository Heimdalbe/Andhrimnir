import type { Session } from '../session/SessionContext'

export function hasStaffRole(session: Session | null | undefined, role: 'Kassa' | 'Keuken') {
  return session?.roles.includes(role) || session?.roles.includes('Beheer')
}
