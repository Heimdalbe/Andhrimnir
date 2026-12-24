import { useCallback, useEffect, useState } from 'react'
import { BrowserRouter, Link, Navigate, Outlet, Route, Routes, useNavigate, useOutletContext, useSearchParams } from 'react-router'
import { api, ApiError } from './api'
import banner from './assets/heimdal-banner-white.webp'
import TableNumberPage from './features/table-number/TableNumberPage'
import CustomerNav from './features/menu/CustomerNav'
import WalletPage from './features/wallet/WalletPage'
import CheckoutPage from './features/cart/CheckoutPage'
import OrdersPage from './features/cart/OrdersPage'
import OrderPage from './features/cart/OrderPage'
import MenuPage from './features/menu/MenuPage'
import AccessPage from './features/session/AccessPage'
import { SessionContext, useSession } from './features/session/SessionContext'
import type { Session } from './features/session/SessionContext'

function Protected() {
  const { session } = useSession()
  if (session === undefined) return null
  return !session || session.requiresPasswordChange ? <Navigate to="/inloggen" replace /> : <Outlet />
}

function CustomerLayout() {
  const { session } = useSession()
  const customer = session?.roles.includes('Klant')
  return (
    <div className={`min-h-dvh bg-white text-ink ${customer ? 'pb-17 md:pb-0' : ''}`}>
      <header className="border-b-[3px] border-accent bg-inverse text-white">
        <nav className="mx-auto flex h-16 max-w-5xl items-center justify-between px-6" aria-label="Klantnavigatie">
          <img className="h-auto w-24 md:w-36" src={banner} alt="Heimdal" width="1392" height="440" />
          <div className="flex gap-3 text-xs font-semibold md:gap-4 md:text-sm">
            <Link to="/menu">Menu</Link>
            <Link to="/mandje">Mandje</Link>
            {customer && <Link className="hidden md:block" to="/bestellingen">Bestellingen</Link>}
            {customer && <Link className="hidden md:block" to="/tegoed">Tegoed</Link>}
            <Link to="/account">Account</Link>
          </div>
        </nav>
      </header>
      <Outlet />
      {customer && <CustomerNav />}
    </div>
  )
}

function PreserveTable() {
  const [search] = useSearchParams()
  useEffect(() => {
    const table = search.get('tafel')
    if (table) sessionStorage.setItem('andhrimnir.table', table)
  }, [search])
  return <Outlet />
}

function Home() {
  const [search] = useSearchParams()
  if (search.has('tafel')) return <TableNumberPage />
  return <Navigate to="/menu" replace />
}

function CustomerMenu() {
  const { session } = useSession()
  if (!session?.roles.includes('Klant')) return <Navigate to="/account" replace />
  return <Outlet key={session.userId} context={session.userId} />
}

function CustomerCheckout() {
  const userId = useOutletContext<number>()
  return <CheckoutPage key={userId} userId={userId} />
}

function AccountPage() {
  const { session, refresh } = useSession()
  const navigate = useNavigate()
  const [error, setError] = useState(false)
  const table = sessionStorage.getItem('andhrimnir.table')
  const link = table ? `/tafelnummer?${new URLSearchParams({ tafel: table })}` : '/tafelnummer'

  async function logout() {
    try {
      await api('/api/auth/session', 'DELETE')
      await refresh()
      navigate('/inloggen', { replace: true })
    } catch {
      setError(true)
    }
  }

  return (
    <main className="mx-auto grid max-w-md gap-4 px-6 py-6">
      <h1 className="text-2xl font-extrabold">Account</h1>
      <p>{session?.displayName}</p>
      <Link to={link} className="font-semibold text-primary">Tafelnummer wijzigen</Link>
      {error && <p className="text-danger" role="alert">Uitloggen is mislukt. Probeer opnieuw.</p>}
      <button onClick={logout} className="min-h-12 cursor-pointer rounded-full border border-outline font-bold text-primary">Uitloggen</button>
    </main>
  )
}

export default function App() {
  const [session, setSession] = useState<Session | null>()
  const [connectionError, setConnectionError] = useState(false)
  const refresh = useCallback(async () => {
    try {
      const current = await api<Session>('/api/auth/session')
      setSession(current)
      setConnectionError(false)
      return current
    } catch (error) {
      if (!(error instanceof ApiError) || error.status !== 401) throw error
      setSession(null)
      setConnectionError(false)
      return null
    }
  }, [])

  useEffect(() => {
    void Promise.resolve().then(refresh).catch(() => setConnectionError(true))
  }, [refresh])

  return (
    <SessionContext value={{ session, refresh }}>
      {connectionError && <p role="alert" className="p-4 text-center text-danger">
        Geen verbinding met Andhrímnir. <button className="underline" onClick={() => void Promise.resolve().then(refresh).catch(() => setConnectionError(true))}>Probeer opnieuw</button>
      </p>}
      <BrowserRouter>
        <Routes>
          <Route element={<PreserveTable />}>
            <Route path="/inloggen" element={<AccessPage />} />
            <Route element={<CustomerLayout />}>
              <Route index element={<Home />} />
              <Route path="/tafelnummer" element={<TableNumberPage />} />
              <Route element={<Protected />}>
                <Route element={<CustomerMenu />}>
                  <Route path="/menu" element={<MenuPage />} />
                  <Route path="/tegoed" element={<WalletPage />} />
                  <Route path="/mandje" element={<CustomerCheckout />} />
                  <Route path="/bestellingen" element={<OrdersPage />} />
                  <Route path="/bestellingen/:id" element={<OrderPage />} />
                </Route>
                <Route path="/account" element={<AccountPage />} />
              </Route>
            </Route>
            <Route path="*" element={<Navigate to="/" replace />} />
          </Route>
        </Routes>
      </BrowserRouter>
    </SessionContext>
  )
}
