import { useState } from 'react'
import type { FormEvent } from 'react'
import { Navigate, useNavigate } from 'react-router'
import { api, ApiError } from '../../api'
import banner from '../../assets/heimdal-banner-black.png'
import { useSession } from './SessionContext'

const field = 'h-12 w-full rounded-sm border border-field px-4 text-sm focus-visible:outline-2 focus-visible:outline-primary'
const primary = 'min-h-12 cursor-pointer rounded-full bg-primary px-4 text-sm font-bold text-white disabled:opacity-60 md:rounded-md'

export default function AccessPage() {
  const { session, refresh } = useSession()
  const navigate = useNavigate()
  const [identifier, setIdentifier] = useState('')
  const [secret, setSecret] = useState('')
  const [newPassword, setNewPassword] = useState('')
  const [repeatPassword, setRepeatPassword] = useState('')
  const [first, setFirst] = useState(false)
  const [hasSetupCode, setHasSetupCode] = useState(false)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState('')
  const changing = session?.requiresPasswordChange === true

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (busy) return
    if (changing && (newPassword !== repeatPassword || newPassword === secret)) {
      setError('Kies een nieuw wachtwoord. Beide wachtwoorden moeten overeenkomen.')
      return
    }

    setBusy(true)
    setError('')
    try {
      if (changing) {
        await api('/api/auth/password', 'PUT', { currentPassword: secret, newPassword })
        setSecret('')
        setNewPassword('')
        setRepeatPassword('')
      } else {
        const result = await api<{ requiresPasswordChange: boolean }>('/api/auth/login', 'POST', { identifier, password: secret })
        if (result.requiresPasswordChange) setHasSetupCode(true)
        else setSecret('')
      }
      const account = await refresh()
      if (account && !account.requiresPasswordChange) navigate(account.roles.includes('Klant') ? '/menu' : '/account', { replace: true })
    } catch (failure) {
      if (failure instanceof ApiError && failure.status === 429) {
        setError(`Inloggen is tijdelijk geblokkeerd. Probeer over ${failure.retryAfter || 60} seconden opnieuw.`)
      } else if (failure instanceof ApiError && failure.status === 401) {
        setError(changing ? 'De persoonlijke code klopt niet of je sessie is verlopen.' : 'Controleer je e-mailadres en wachtwoord of persoonlijke code.')
        if (changing) {
          setHasSetupCode(false)
          setSecret('')
          await refresh().catch(() => undefined)
        }
      } else if (failure instanceof ApiError && failure.status === 400 && changing) {
        setError('Kies een nieuw wachtwoord van 8 tot 128 tekens.')
      } else {
        setError('Er ging iets mis. Probeer het opnieuw.')
      }
    } finally {
      setBusy(false)
    }
  }

  if (session === undefined) return null
  if (session && !changing) return <Navigate to={session.roles.includes('Klant') ? '/menu' : '/account'} replace />

  return (
    <main className="min-h-dvh bg-white md:grid md:place-items-center md:bg-[#f4f6f3]">
      <div className="mx-auto w-full max-w-[390px] px-6 pt-5 md:grid md:max-w-[960px] md:grid-cols-[1fr_390px] md:items-center md:gap-24 md:py-12">
        <div>
          <img src={banner} alt="Heimdal" width="1203" height="381" className="mb-14 h-auto w-[180px] md:mb-5" />
          <h1 className="hidden text-[40px] font-extrabold md:block">LAN-catering</h1>
          <p className="hidden max-w-sm text-sm text-secondary md:block">Bestel eten en drank en haal je bestelling op aan de balie.</p>
        </div>

        <form className="grid gap-4 md:rounded-lg md:border md:border-outline md:bg-white md:p-8" onSubmit={submit}>
          <h2 className="text-2xl font-extrabold md:text-xl">{changing ? 'Registreren' : 'Inloggen'}</h2>
          {changing ? (
            <>
              <p className="text-sm text-secondary">Kies een eigen wachtwoord voor je account.</p>
              <p className="text-sm font-semibold">{session.displayName}</p>
              {!hasSetupCode && <label className="grid gap-2 text-sm font-semibold">Persoonlijke code
                <input className={field} type="password" autoComplete="current-password" value={secret} required onChange={(event) => setSecret(event.target.value)} />
              </label>}
              <label className="grid gap-2 text-sm font-semibold">Nieuw wachtwoord
                <input className={field} type="password" autoComplete="new-password" value={newPassword} minLength={8} maxLength={128} required onChange={(event) => setNewPassword(event.target.value)} />
              </label>
              <label className="grid gap-2 text-sm font-semibold">Herhaal wachtwoord
                <input className={field} type="password" autoComplete="new-password" value={repeatPassword} minLength={8} maxLength={128} required onChange={(event) => setRepeatPassword(event.target.value)} />
              </label>
              <aside className="border-l-[3px] border-primary px-4 py-3 text-sm text-secondary">
                <strong className="block text-ink">E-mailadres corrigeren?</strong> Ga naar de kassa aan de ingang.
              </aside>
            </>
          ) : (
            <>
              {first && <p className="text-sm text-secondary">Meld je aan met de persoonlijke code die je hebt gekregen.</p>}
              <label className="grid gap-2 text-sm font-semibold">E-mailadres
                <input className={field} type="text" inputMode="email" autoComplete="username" value={identifier} maxLength={255} required onChange={(event) => setIdentifier(event.target.value)} />
              </label>
              <label className="grid gap-2 text-sm font-semibold">{first ? 'Persoonlijke code' : 'Wachtwoord'}
                <input className={field} type="password" autoComplete="current-password" value={secret} maxLength={128} required onChange={(event) => setSecret(event.target.value)} />
              </label>
            </>
          )}
          {error && <p role="alert" className="text-sm text-danger">{error}</p>}
          <button type="submit" className={primary} disabled={busy}>{changing ? 'Wachtwoord opslaan' : 'Inloggen'}</button>
          {!changing && <>
            <button type="button" className="min-h-12 cursor-pointer rounded-full border border-outline text-sm font-semibold text-primary md:min-h-8 md:border-0 md:text-left md:text-ink" onClick={() => setFirst((value) => !value)}>{first ? 'Terug naar inloggen' : 'Registreren'}</button>
            <p className="text-[13px] text-secondary">Wachtwoord vergeten? Ga naar de kassa.</p>
          </>}
        </form>
      </div>
    </main>
  )
}
