import { useCallback, useEffect, useState } from 'react'
import { Link, useParams } from 'react-router'
import { api, ApiError } from '../../api'
import { useUpdates } from '../../realtime'
import { cents, coins } from '../menu/menu'
import { time } from './time'

type Part = {
  id: number; pickupNumber: string; status: string; itemName: string; quantity: number
  unitPrice: number; pickupAt: string | null; slotStart: string | null
  options: { name: string }[]
  cancellation: { status: string; reason: string | null } | null
}
type Order = { id: number; number: number; totalCoins: number; tableNumber: string | null; parts: Part[] }

export default function OrderPage() {
  const { id } = useParams()
  const [order, setOrder] = useState<Order>()
  const [message, setMessage] = useState('')
  const [confirmation, setConfirmation] = useState<number[]>([])
  const [busy, setBusy] = useState(false)
  const refresh = useCallback(() => {
    void api<Order>(`/api/orders/${id}`).then(setOrder).catch(() => setMessage('Je bestelling kon niet worden opgehaald.'))
  }, [id])
  useEffect(() => { void Promise.resolve().then(refresh) }, [refresh])
  useUpdates('/hubs/order-updates', 'OrdersChanged', refresh)

  async function cancel() {
    setBusy(true)
    setMessage('')
    try {
      await api(`/api/orders/${id}/cancellation-requests`, 'POST', { partIds: confirmation })
      setConfirmation([])
    } catch (error) {
      setMessage(error instanceof ApiError && error.status === 409
        ? 'Dit deel kan niet meer worden geannuleerd.' : 'Je aanvraag kon niet worden verstuurd.')
    } finally {
      refresh()
      setBusy(false)
    }
  }

  const eligible = order?.parts.filter(part => part.status === 'Nieuw' && part.cancellation?.status !== 'InBehandeling') ?? []

  return (
    <main className="mx-auto max-w-3xl space-y-5 px-6 py-6">
      <h1 className="text-2xl font-extrabold">{order ? `Bestelling #${String(order.number).padStart(3, '0')}` : 'Bestelling'}</h1>
      {message && <p role="alert" className="text-sm text-danger">{message}</p>}
      {order && <>
        <p className="text-sm text-secondary">Afhalen aan de balie{order.tableNumber && ` · tafel ${order.tableNumber}`}</p>
        <ul className="divide-y divide-outline border-y border-outline">
          {order.parts.map(part => <li key={part.id} className="space-y-2 py-4">
            <div className="flex justify-between gap-4 font-semibold"><span>{part.pickupNumber} · {part.quantity}× {part.itemName}</span><span>{coins(cents(part.unitPrice) * part.quantity)}</span></div>
            <p className="text-sm text-secondary">{part.options.map(option => option.name).join(' · ')}</p>
            <p className="text-sm font-bold text-primary">{part.status}{part.slotStart && part.pickupAt && ` · afhalen om ${time(part.pickupAt)}`}</p>
            {part.cancellation && <p className="text-sm">
              Annulatie {part.cancellation.status === 'InBehandeling' ? 'in behandeling' : part.cancellation.status.toLowerCase()}
              {part.cancellation.reason && ` · ${part.cancellation.reason}`}
            </p>}
            {eligible.includes(part) && !confirmation.length && <button onClick={() => setConfirmation([part.id])} className="cursor-pointer text-sm font-semibold text-primary">Vraag annulering voor {part.itemName}</button>}
          </li>)}
        </ul>
        <p className="font-bold">Betaald · {coins(order.totalCoins * 100)}</p>
        {eligible.length > 1 && eligible.length === order.parts.length && !confirmation.length &&
          <button onClick={() => setConfirmation(eligible.map(part => part.id))} className="block cursor-pointer text-sm font-semibold text-primary">Vraag annulering voor alle items</button>}
        {confirmation.length > 0 && <section className="grid gap-3 border-l-[3px] border-primary p-4" aria-label="Annulering bevestigen">
          <h2 className="font-bold">Wil je annuleren?</h2>
          <p className="text-sm">De keuken beoordeelt je aanvraag. Bij goedkeuring komt je tegoed terug.</p>
          <div className="flex flex-wrap gap-3">
            <button disabled={busy} onClick={() => void cancel()} className="min-h-11 cursor-pointer rounded-full bg-primary px-4 text-sm font-bold text-white">Vraag annulering aan</button>
            <button disabled={busy} onClick={() => setConfirmation([])} className="min-h-11 cursor-pointer rounded-full border border-outline px-4 text-sm">Toch behouden</button>
          </div>
        </section>}
      </>}
      <Link to="/menu" className="block font-semibold text-primary">Terug naar menu</Link>
    </main>
  )
}
