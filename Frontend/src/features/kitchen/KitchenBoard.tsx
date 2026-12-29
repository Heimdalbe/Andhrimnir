import { useCallback, useEffect, useRef, useState } from 'react'
import { Link } from 'react-router'
import { api, ApiError } from '../../api'
import { useUpdates } from '../../realtime'
import { localTime } from '../event-settings/time'
import StaffLayout from '../staff/StaffLayout'
import TicketActions from './TicketActions'
import { overdue, preparationTotals, stages, type Ticket } from './board'

function signal(audio: AudioContext) {
  const tone = audio.createOscillator()
  const volume = audio.createGain()
  tone.frequency.value = 880
  volume.gain.value = 0.18
  volume.gain.exponentialRampToValueAtTime(0.001, audio.currentTime + 0.45)
  tone.connect(volume).connect(audio.destination)
  tone.start()
  tone.stop(audio.currentTime + 0.45)
}

function OrderCard({ part, late, total, refresh }: { part: Ticket; late: boolean; total: number; refresh: () => Promise<void> }) {
  return (
    <article className={'rounded-md border bg-white text-base wrap-anywhere ' + (late ? 'border-danger' : 'border-outline')}>
      <header className={'flex flex-wrap items-center justify-between gap-1 rounded-t-sm px-4 py-3 font-bold ' + (late ? 'bg-danger text-white' : 'bg-ink text-white')}>
        <h3 className="text-2xl font-extrabold">#{part.number}</h3>
        <span>{late && 'Te laat · '}{part.slotStart ? localTime(part.slotStart).slice(11, 16) + '–' + localTime(part.pickupAt).slice(11, 16) : 'Direct'}</span>
      </header>
      <div className="space-y-2 p-4">
        {part.partCount > 1 && <p className="text-sm font-bold text-primary">Deel {part.sequence} van {part.partCount}</p>}
        <p className="font-semibold">{part.nickname}{part.tableNumber && ' · Tafel ' + part.tableNumber}</p>
        <div className="border-t border-outline pt-2">
          <p className="text-lg font-bold">{part.quantity} × {part.itemName ?? 'Artikel'}</p>
          {part.options.length > 0 && <p>{part.options.join(' · ')}</p>}
        </div>
        {part.note && <p className="border-l-4 border-danger bg-danger/5 p-2 font-bold text-danger">{part.note}</p>}
        {!part.hasDevice && <span className="inline-block rounded bg-primary/10 px-2 py-1 text-sm font-bold text-primary">Zonder toestel</span>}
        <p className="text-sm font-semibold text-secondary">{part.preparationMinutes != null && part.preparationMinutes + ' min/stuk · '}{total} min totaal</p>
      </div>
      <TicketActions key={part.requestId} part={part} refresh={refresh} />
    </article>
  )
}

export default function KitchenBoard() {
  const [parts, setParts] = useState<Ticket[]>()
  const [failed, setFailed] = useState(false)
  const [now, setNow] = useState(Date.now)
  const [sound, setSound] = useState(false)
  const audio = useRef<AudioContext | null>(null)
  const known = useRef<Set<number> | null>(null)
  const request = useRef(0)

  const refresh = useCallback(async () => {
    const current = ++request.current
    try {
      const next = await api<Ticket[]>('/api/kitchen/orders')
      if (current !== request.current) return
      const previous = known.current
      known.current = new Set(next.map(part => part.orderId))
      setNow(Date.now())
      setParts(next)
      setFailed(false)
      if (previous && audio.current && next.some(part => !previous.has(part.orderId))) signal(audio.current)
    } catch (error) {
      if (current !== request.current) return
      if (error instanceof ApiError && [401, 403].includes(error.status)) setParts(undefined)
      setFailed(true)
    }
  }, [])

  useUpdates('/hubs/order-updates', 'KitchenChanged', refresh)
  useEffect(() => {
    const initial = setTimeout(refresh, 0)
    const timer = setInterval(() => {
      setNow(Date.now())
      void refresh()
    }, 30000)
    return () => {
      clearTimeout(initial)
      clearInterval(timer)
      void audio.current?.close()
    }
  }, [refresh])

  async function toggleSound() {
    if (audio.current) {
      void audio.current.close()
      audio.current = null
      setSound(false)
    } else {
      audio.current = new AudioContext()
      await audio.current.resume()
      setSound(true)
    }
  }

  const tickets = parts ?? []
  const totals = preparationTotals(tickets)
  const late = tickets.filter(part => overdue(part, now)).length
  return (
    <StaffLayout title="Bestellingenbord">
      <div className="p-5 md:p-8">
        <div className="mb-6 flex flex-wrap items-center gap-3 font-bold">
          <p className={'mr-auto text-lg ' + (late ? 'text-danger' : 'text-primary')} aria-live="polite">{late} te laat</p>
          <button type="button" aria-pressed={sound} onClick={toggleSound} className="cursor-pointer rounded border border-field bg-white px-4 py-3 hover:border-primary">Geluid {sound ? 'aan' : 'uit'}</button>
          <Link className="rounded bg-primary px-4 py-3 text-white hover:bg-inverse" to="/keuken/voorraad">Voorraad &amp; toestellen</Link>
        </div>
        {failed && <p role="alert" className="mb-4 font-semibold text-danger">Bord niet bijgewerkt. <button className="cursor-pointer underline" onClick={refresh}>Opnieuw proberen</button></p>}
        {!parts && !failed && <p>Bestellingen laden…</p>}
        {parts && <div className="grid gap-5 sm:grid-cols-2 xl:grid-cols-4">
          {stages.map(stage => {
            const column = tickets.filter(part => part.status === stage)
            return (
              <section key={stage} className="min-w-0 space-y-3">
                <h2 className="flex items-center justify-between border-b-2 border-primary pb-2 text-xl font-extrabold">{stage}<span className="rounded bg-primary px-2 text-base text-white">{column.length}</span></h2>
                {column.map(part => <OrderCard refresh={refresh} key={part.id} part={part} late={overdue(part, now)} total={totals.get(part.orderId) ?? 0} />)}
                {!column.length && <p className="text-secondary">Geen bestellingen</p>}
              </section>
            )
          })}
        </div>}
      </div>
    </StaffLayout>
  )
}
