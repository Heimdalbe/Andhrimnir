import type { ReactNode } from 'react'
import { Link, NavLink } from 'react-router'
import { useSession } from '../session/SessionContext'
import { hasStaffRole } from './access'
import helm from './heimdal.png'
import settings from './settings.svg'
import menu from './menu.svg'
import participants from './participants.svg'

const destinations = [
  { role: 'Keuken', path: '/keuken/menu', label: 'Menu & voorraad', icon: menu },
  { role: 'Keuken', path: '/keuken/voorraad', label: 'Voorraad', icon: menu },
  { role: 'Keuken', path: '/keuken/capaciteit', label: 'Capaciteit', icon: settings },
  { role: 'Kassa', path: '/kassa', label: 'Deelnemer zoeken', icon: participants },
  { role: 'Kassa', path: '/kassa/instellingen', label: 'Instellingen', icon: settings },
] as const

export default function StaffLayout({ title, children }: { title: string; children: ReactNode }) {
  const { session } = useSession()
  return (
    <div className="min-h-dvh bg-[#f4f5f2] text-sm text-ink md:grid md:grid-cols-[224px_1fr]">
      <aside className="flex flex-wrap items-center justify-between gap-5 bg-inverse p-5 text-white md:flex-col md:items-stretch md:justify-start md:py-8">
        <div className="flex items-center gap-3 text-base font-semibold"><img width="28" height="28" src={helm} alt="" />Andhrímnir</div>
        <nav className="flex flex-wrap gap-2 md:flex-col" aria-label="Medewerkers">
          {destinations.filter(({ role }) => hasStaffRole(session, role)).map(({ path, label, icon }) => (
            <NavLink end key={path} to={path} className={({ isActive }) =>
              'flex items-center gap-3 rounded border-l-3 p-3 font-semibold ' +
              (isActive ? 'border-accent bg-primary' : 'border-transparent hover:bg-white/10')}>
              <img src={icon} alt="" />{label}
            </NavLink>
          ))}
        </nav>
        <Link to="/account" className="break-all font-semibold hover:underline md:mt-auto">{session?.displayName} · Account</Link>
      </aside>
      <main className="min-w-0">
        <header className="border-b border-outline bg-white px-5 py-5 md:px-8">
          <h1 className="text-2xl font-extrabold">{title}</h1>
          <p className="mt-1 text-secondary">Heimdal LAN</p>
        </header>
        {children}
      </main>
    </div>
  )
}
