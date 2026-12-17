import { useEffect, useRef, useState, type SubmitEvent } from 'react'
import { Link } from 'react-router'
import { api, ApiError } from '../../api'
import { useSession } from '../session/SessionContext'
import { localTime, toInstant } from './time'
import helm from './heimdal.png'
import settings from './settings.svg'
import alertIcon from './alert.svg'

const endpoint = '/api/event-settings'
const times = [
  ['orderingStartsAt', 'Bestellen vanaf'],
  ['warmOrderingEndsAt', 'Warm eten tot'],
  ['orderingEndsAt', 'Alle bestellingen tot'],
] as const

type Settings = Record<typeof times[number][0], string | null> & {
  slotDurationMinutes: number
  minimumPreparationMinutes: number
  orderingPaused: boolean
}

const button = 'min-h-12 cursor-pointer rounded-full px-4 font-semibold disabled:opacity-60'
const primary = button + ' bg-primary text-white hover:brightness-90'
const secondary = button + ' border border-outline bg-white text-primary hover:bg-gray-50'
const panel = 'grid content-start gap-4 border-t border-outline bg-white p-4'
const input = 'mt-2 block h-12 w-full min-w-0 rounded border border-field px-3 font-normal'

export default function EventSettingsPage() {
  const { session } = useSession()
  const [event, setEvent] = useState<Settings>()
  const [error, setError] = useState('')
  const [message, setMessage] = useState('')
  const [busy, setBusy] = useState(false)
  const dialog = useRef<HTMLDialogElement>(null)

  useEffect(() => {
    let active = true
    api<Settings>(endpoint).then(data => {
      if (active) setEvent(data)
    }).catch(() => {
      if (active) setError('Instellingen laden mislukt. Vernieuw de pagina.')
    })
    return () => { active = false }
  }, [])

  async function update(change: Partial<Settings>) {
    if (!event || busy) return
    const paused = change.orderingPaused
    setBusy(true)
    setMessage('')
    setError('')
    try {
      if (paused === undefined) {
        await api(endpoint, 'PUT', change)
        setMessage('Instellingen opgeslagen.')
      } else {
        await api(endpoint + '/ordering-paused', 'PUT', { paused })
        setMessage(paused ? 'Bestellen gepauzeerd.' : 'Pauze opgeheven.')
      }
      setEvent({ ...event, ...change })
    } catch (e) {
      setError(e instanceof ApiError && [401, 403].includes(e.status)
        ? 'Geen toegang. Meld je opnieuw aan.'
        : 'Wijziging mislukt. Controleer de instellingen en probeer opnieuw.')
    } finally {
      setBusy(false)
    }
  }

  function save(e: SubmitEvent<HTMLFormElement>) {
    e.preventDefault()
    if (!event) return
    setMessage('')
    const data = new FormData(e.currentTarget)
    const [start, warmEnd, end] = times.map(([key]) => toInstant(data.get(key + 'Date') + 'T' + data.get(key), event[key]))
    if (!start || !warmEnd || !end) return setError('Kies een ander tijdstip. Dit uur bestaat niet of komt dubbel voor door de uurwisseling.')
    if (Date.parse(start) >= Date.parse(warmEnd) || Date.parse(warmEnd) > Date.parse(end))
      return setError('Warm eten moet na de start en uiterlijk bij het einde van de bestellingen stoppen.')
    void update({
      orderingStartsAt: start, warmOrderingEndsAt: warmEnd, orderingEndsAt: end,
      slotDurationMinutes: Number(data.get('slotDurationMinutes')),
      minimumPreparationMinutes: Number(data.get('minimumPreparationMinutes')),
    })
  }

  return (
    <div className="min-h-dvh bg-[#f4f5f2] text-sm text-ink md:grid md:grid-cols-[224px_1fr]">
      <aside className="flex flex-wrap items-center justify-between gap-5 bg-inverse p-5 text-white md:flex-col md:items-stretch md:justify-start md:py-8">
        <div className="flex items-center gap-3 text-base font-semibold"><img width="28" height="28" src={helm} alt="" />Andhrímnir</div>
        <div className="hidden items-center gap-3 rounded border-l-3 border-accent bg-primary p-3 font-semibold md:flex">
          <img src={settings} alt="" />Instellingen
        </div>
        <Link to="/account" className="break-all font-semibold hover:underline md:mt-auto">{session?.displayName} · Account</Link>
      </aside>
      <main className="min-w-0">
        <header className="border-b border-outline bg-white px-5 py-5 md:px-8">
          <h1 className="text-2xl font-extrabold">Evenement instellen</h1>
          <p className="mt-1 text-secondary">Heimdal LAN</p>
        </header>
        <div className="p-4 md:px-8 md:py-6">
          {event && <form onSubmit={save} onChange={() => { setMessage(''); setError('') }}>
            <fieldset disabled={busy} className="grid min-w-0 gap-6 lg:grid-cols-2">
              <div className={panel}>
                {times.map(([key, label]) => {
                  const [date, time] = localTime(event[key]).split('T')
                  return <fieldset key={key} className="grid min-w-0 grid-cols-[minmax(0,1fr)_6rem] gap-2">
                    <legend className="font-semibold">{label}</legend>
                    <input className={input} aria-label={label + ' datum'} type="date" name={key + 'Date'} required defaultValue={date} />
                    <input className={input} aria-label={label + ' uur'} name={key} placeholder="UU:MM" required
                      pattern="([01][0-9]|2[0-3]):[0-5][0-9](:[0-5][0-9])?" title="Geef een uur in zoals 18:30"
                      defaultValue={time?.replace(/:00$/, '')} />
                  </fieldset>
                })}
                <p className="text-secondary">Alle tijden zijn in Belgische tijd (Europe/Brussels).</p>
              </div>
              <div className="grid content-start gap-6">
                <div className={panel + ' sm:grid-cols-2'}>
                  <label className="min-w-0 font-semibold">Tijdslotduur · minuten
                    <input className={input} type="number" name="slotDurationMinutes" required min="1" max="50339" defaultValue={event.slotDurationMinutes} />
                  </label>
                  <label className="min-w-0 font-semibold">Voorbereiding · minuten
                    <input className={input} type="number" name="minimumPreparationMinutes" required min="0" max="50339" defaultValue={event.minimumPreparationMinutes} />
                  </label>
                </div>
                <div className={'flex items-start gap-3 border-l-4 bg-white p-4 ' + (event.orderingPaused ? 'border-danger' : 'border-secondary')}>
                  <img src={alertIcon} alt="" />
                  <div>
                    <p className="font-semibold">{event.orderingPaused ? 'Bestellen gepauzeerd' : 'Bestellen volgens planning'}</p>
                    <p className="mt-1 text-secondary">Een pauze blokkeert nieuwe bestellingen. Bevestigde bestellingen blijven in behandeling.</p>
                  </div>
                </div>
              </div>
              <div className="flex flex-wrap gap-3 lg:col-span-2">
                <button className={secondary} type="button" onClick={() => event.orderingPaused ? void update({ orderingPaused: false }) : dialog.current?.showModal()}>
                  {event.orderingPaused ? 'Bestellen hervatten' : 'Bestellen pauzeren'}
                </button>
                <button className={primary}>Instellingen opslaan</button>
              </div>
            </fieldset>
          </form>}
          {error && <p role="alert" className="mt-4 text-danger">{error}</p>}
          <p role="status" className="mt-4 text-primary">{event || error ? message : 'Instellingen laden…'}</p>
        </div>
        <dialog ref={dialog} aria-labelledby="pause-title" className="m-auto w-[min(540px,92vw)] p-8 text-ink backdrop:bg-black/50">
          <h2 id="pause-title" className="text-xl font-bold">Nieuwe orders pauzeren?</h2>
          <p className="my-5">Bevestigde bestellingen blijven gewoon in de keuken. De pauze gaat meteen in.</p>
          <form method="dialog" className="flex gap-3">
            <button className={secondary}>Terug</button>
            <button className={primary} onClick={() => void update({ orderingPaused: true })}>Pauzeren</button>
          </form>
        </dialog>
      </main>
    </div>
  )
}
