import { useEffect, useRef, useState } from 'react'
import { Link, useNavigate } from 'react-router'
import { api, ApiError } from '../../api'
import { cents, coins } from '../menu/menu'
import type { Category } from '../menu/menu'
import { lineKey, useCart } from './cart'
import { useWallet } from '../wallet/useWallet'
import { time } from './time'

type Slot = { lineNumber: number; slotStart: string | null; pickupAt: string }
type Plan = { lines: Slot[] }
type Problem = { error?: string; message?: string; newPlan?: Plan; errors?: Record<string, string[]> }

const action = 'min-h-12 cursor-pointer rounded-full bg-primary px-4 font-bold text-white disabled:opacity-50'
const field = 'w-full rounded-sm border border-field p-3 text-sm focus-visible:outline-2 focus-visible:outline-primary'
export default function CheckoutPage({ userId }: { userId: number }) {
  const { lines, save } = useCart(userId)
  const [menu, setMenu] = useState<Category[]>()
  const wallet = useWallet(lines.length > 0)
  const [plans, setPlans] = useState<Plan[]>([])
  const [selection, setSelection] = useState(0)
  const [review, setReview] = useState(false)
  const [table, setTable] = useState(() => sessionStorage.getItem('andhrimnir.table') ?? '')
  const [note, setNote] = useState('')
  const [message, setMessage] = useState('')
  const [busy, setBusy] = useState(false)
  const sending = useRef(false)
  const navigate = useNavigate()
  const cartKey = `andhrimnir.checkout.${userId}`
  const plan = plans[selection]

  function refresh() {
    return api<Category[]>('/api/menu').then(setMenu)
  }

  useEffect(() => {
    void Promise.resolve().then(refresh).catch(() => setMessage('Je mandje kon niet worden geladen. Probeer opnieuw.'))
  }, [])

  const items = menu?.flatMap(category => category.items)
  const cart = lines.map(line => {
    const item = items?.find(value => value.id === line.itemId)
    const options = line.options.map(choice => item?.optionGroups.find(value => value.id === choice.groupId)
      ?.options.find(option => option.id === choice.optionId))
    const unavailable = !item || item.isSoldOut || item.isPaused || item.currentStock < line.quantity ||
      options.some(option => !option || option.isSoldOut || option.currentStock !== null && option.currentStock < line.quantity)
    const subtotal = (cents(item?.price ?? 0) + options.reduce((sum, option) => sum + cents(option?.surcharge ?? 0), 0)) * line.quantity
    return { line, item, options, unavailable, subtotal }
  })
  const total = cart.reduce((sum, line) => sum + line.subtotal, 0)
  const valid = cart.length > 0 && cart.every(line => !line.unavailable && line.subtotal % 100 === 0)
  const canPay = wallet != null && wallet.balanceCoins * 100 >= total

  async function getPlan() {
    if (!valid || busy) return
    setBusy(true)
    setMessage('')
    const data = lines.map(line => ({ menuItemId: line.itemId, quantity: line.quantity }))
    try {
      const first = await api<Plan>('/api/capacity/plan', 'POST', { lines: data })
      const warm = first.lines.filter(line => line.slotStart)
      const choices = [first]
      if (warm.length && warm.every(line => line.slotStart === warm[0].slotStart)) {
        const later = await api<Plan>('/api/capacity/plan', 'POST', { lines: data, desiredSlotStart: warm[0].pickupAt })
          .catch(() => undefined)
        const laterWarm = later?.lines.filter(line => line.slotStart) ?? []
        if (later && laterWarm.length === warm.length && laterWarm.every(line =>
          line.slotStart === laterWarm[0].slotStart && line.slotStart !== warm[0].slotStart)) choices.push(later)
      }
      setPlans(choices)
      setSelection(0)
      setReview(true)
    } catch (error) {
      setMessage(problem(error).message ?? 'We konden geen afhaaltijd vinden. Controleer je mandje en probeer opnieuw.')
    } finally {
      setBusy(false)
    }
  }

  async function confirm() {
    if (!plan || !valid || !canPay || sending.current) return
    const order = {
      expectedTotalCoins: total / 100,
      tableNumber: table.trim().toUpperCase() || null,
      note: note.trim() || null,
      lines: lines.map((line, index) => ({
        menuItemId: line.itemId, quantity: line.quantity, options: line.options,
        slotStart: plan.lines.find(value => value.lineNumber === index + 1)?.slotStart ?? null,
      })),
    }
    const fingerprint = JSON.stringify(order)
    let confirmationKey = crypto.randomUUID()
    try {
      const previous = JSON.parse(sessionStorage.getItem(cartKey) ?? 'null') as { fingerprint: string; key: string } | null
      if (previous?.fingerprint === fingerprint) confirmationKey = previous.key as typeof confirmationKey
    } catch {
      sessionStorage.removeItem(cartKey)
    }
    sessionStorage.setItem(cartKey, JSON.stringify({ fingerprint, key: confirmationKey }))
    sending.current = true
    setBusy(true)
    setMessage('')
    try {
      const response = await api<{ id: number }>('/api/orders', 'POST', { ...order, confirmationKey })
      sessionStorage.removeItem(cartKey)
      save([])
      if (order.tableNumber) sessionStorage.setItem('andhrimnir.table', order.tableNumber)
      else sessionStorage.removeItem('andhrimnir.table')
      navigate(`/bestellingen/${response.id}`, { replace: true })
    } catch (error) {
      const result = problem(error)
      if (result.newPlan) {
        setPlans([result.newPlan])
        setSelection(0)
      }
      if (result.error === 'PriceChanged' || result.error === 'ItemUnavailable' || result.error === 'OptionsUnavailable' ||
          result.error === 'InsufficientBalance') await refresh().catch(() => undefined)
      setMessage(result.message ?? Object.values(result.errors ?? {}).flat()[0] ??
        'De bevestiging kon niet worden opgehaald. Probeer opnieuw met hetzelfde mandje.')
    } finally {
      sending.current = false
      setBusy(false)
    }
  }

  const pickupTimes = [...new Set(plan?.lines.filter(line => line.slotStart).map(line => time(line.pickupAt)))]

  return (
    <main className="mx-auto max-w-3xl space-y-5 px-6 pt-6 pb-26 md:pb-6">
      <h1 className="text-2xl font-extrabold">{review ? 'Bestelling controleren' : 'Jouw mandje'}</h1>
      {message && <div role="alert" className="border-l-[3px] border-danger px-4 py-2 text-sm text-danger">
        {message}
        {!menu && <button className="ml-2 underline" onClick={() => void refresh().then(() => setMessage('')).catch(() => undefined)}>Probeer opnieuw</button>}
      </div>}
      {!menu && !message && <p role="status">Mandje laden…</p>}
      {lines.length === 0 && <p>Je mandje is leeg. <Link className="font-semibold text-primary" to="/menu">Bekijk het menu</Link></p>}
      {review && <section className="space-y-3 border-y border-outline py-4">
        <button disabled={busy} className="cursor-pointer font-semibold text-primary" onClick={() => setReview(false)}>Mandje aanpassen</button>
        <p className="font-bold">{pickupTimes.length ? `Afhalen vanaf ${pickupTimes.join(' en ')}` : 'Direct afhalen na bevestiging'}</p>
        <p className="text-sm text-secondary">Afhaalbalie · geen bediening aan tafel</p>
        {plans.length > 1 && <label className="grid gap-1 text-sm font-semibold">Kies je afhaaltijd
          <select className={field} disabled={busy} value={selection} onChange={(event) => setSelection(Number(event.target.value))}>
            {plans.map((value, index) => <option key={index} value={index}>{index === 0 ? 'Zo snel mogelijk · ' : ''}{time(value.lines.find(line => line.slotStart)!.pickupAt)}</option>)}
          </select>
        </label>}
      </section>}
      {menu && <ul className="divide-y divide-outline">
        {cart.map(({ line, item, options, unavailable, subtotal }, index) => {
          const slot = plan?.lines.find(value => value.lineNumber === index + 1)
          return <li key={lineKey(line)} className="grid grid-cols-[1fr_auto] gap-3 py-4">
            <div>
              <p className="font-semibold">{line.quantity}× {item?.name ?? 'Product niet meer beschikbaar'}</p>
              <p className="text-sm text-secondary">{options.map(option => option?.name ?? 'Optie niet meer beschikbaar').join(' · ')}</p>
              {review && slot && <p className="text-sm text-primary">{slot.slotStart ? `Afhalen om ${time(slot.pickupAt)}` : 'Direct afhalen'}</p>}
              {unavailable && <p className="text-sm text-danger">Deze lijn is niet meer beschikbaar in dit aantal.</p>}
              {subtotal % 100 !== 0 && <p className="text-sm text-danger">Pas het aantal of de opties aan voor een heel aantal Coins per bestellijn.</p>}
              {!review && <div className="mt-2 flex items-center gap-3 text-sm">
                <label>Aantal <input type="number" min={1} value={line.quantity} disabled={busy} className="w-16 rounded border border-outline p-1"
                  onChange={(event) => {
                    const quantity = Number(event.target.value)
                    if (Number.isSafeInteger(quantity) && quantity > 0)
                      save(lines.map((entry, pos) => pos === index ? { ...entry, quantity } : entry))
                  }} /></label>
                <button disabled={busy} className="cursor-pointer text-danger" onClick={() => save(lines.filter((_, pos) => pos !== index))}>Verwijder</button>
              </div>}
            </div>
            <strong className="text-sm">{coins(subtotal)}</strong>
          </li>
        })}
      </ul>}
      {review && <div className="grid gap-4">
        <label className="grid gap-2 text-sm font-semibold">Tafelnummer
          <input className={field} maxLength={20} value={table} disabled={busy} onChange={(event) => setTable(event.target.value)} />
        </label>
        <label className="grid gap-2 text-sm font-semibold">Opmerking · optioneel
          <textarea className={field} maxLength={200} value={note} disabled={busy} onChange={(event) => setNote(event.target.value)} />
          <span className="text-secondary">{note.length}/200 tekens</span>
        </label>
      </div>}
      {cart.length > 0 && menu && <div className="grid gap-3 border-t border-outline pt-4">
        <div className="flex justify-between font-bold"><span>Totaal</span><span>{coins(total)}</span></div>
        {wallet === null && <p role="alert" className="text-danger">Tegoed niet beschikbaar. We proberen opnieuw.</p>}
        {wallet && <div className="flex justify-between text-sm"><span>Beschikbaar tegoed</span><span>{coins(wallet.balanceCoins * 100)}</span></div>}
        {wallet && !canPay && <p className="text-sm text-danger">Je hebt onvoldoende tegoed. Laad op bij de kassa.</p>}
        <div className="fixed inset-x-0 bottom-17 z-10 border-t border-outline bg-white px-6 py-3 md:static md:border-0 md:p-0">
          {review
            ? <button className={`${action} w-full`} disabled={busy || !valid || !canPay} onClick={() => void confirm()}>Bevestigen en {coins(total)} betalen</button>
            : <button className={`${action} w-full`} disabled={busy || !valid} onClick={() => void getPlan()}>Kies je afhaaltijd</button>}
        </div>
      </div>}
    </main>
  )
}

function problem(error: unknown): Problem {
  return error instanceof ApiError && error.body && typeof error.body === 'object' ? error.body as Problem : {}
}
