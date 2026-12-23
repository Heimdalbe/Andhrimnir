import { useEffect, useRef, useState } from 'react'
import { api } from '../../api'
import { price } from '../menu-management/menu'
import TopUp from './TopUp'
import StaffLayout from '../staff/StaffLayout'

type Participant = { id: number; name: string; nickname: string }
type Transaction = { id: number; type: string; occurredAt: string; amountCoins: number }
type Part = {
  id: number; number: number; sequence: number; partCount: number
  itemName: string | null; quantity: number; status: string
}
type Detail = {
  account: Participant & { isActive: boolean; balanceCoins: number; transactions: Transaction[] }
  orders: Part[]
}

const timestamp = new Intl.DateTimeFormat('nl-BE', {
  timeZone: 'Europe/Brussels', day: 'numeric', month: 'short', hour: '2-digit', minute: '2-digit',
})
const panel = 'rounded-lg border border-outline bg-white p-5'
const row = 'flex items-center justify-between gap-3 py-3 last:pb-0'

function useLookup<T>(path: string, delay = 0) {
  const [result, setResult] = useState<T | null>()
  useEffect(() => {
    let active = true
    const timer = setTimeout(async () => {
      try {
        const response = await api<T>(path)
        if (active) setResult(response)
      } catch {
        if (active) setResult(null)
      }
    }, delay)
    return () => {
      active = false
      clearTimeout(timer)
    }
  }, [path, delay])
  return [result, setResult] as const
}

export default function ParticipantsPage() {
  const [query, setQuery] = useState('')
  const search = useRef<HTMLInputElement>(null)
  const [amounts] = useLookup<{ amountsCoins: number[] }>('/api/wallet/top-up-amounts')
  const term = query.trim()
  return (
    <StaffLayout title="Kassa">
      <div className="grid items-start gap-5 p-5 md:p-8 lg:grid-cols-[minmax(16rem,19rem)_1fr] lg:grid-rows-[max-content_1fr] lg:gap-x-8">
        <label className="grid gap-2 font-semibold">
          Zoek deelnemer
          <input ref={search} type="search" autoComplete="off" maxLength={511} placeholder="Naam of nickname"
            className="min-w-0 rounded border border-field bg-white p-3 font-normal focus:outline-primary"
            value={query} onChange={event => setQuery(event.target.value)} />
        </label>
        {term && <Matches key={term} term={term} amounts={amounts?.amountsCoins} onNext={() => {
          setQuery('')
          search.current?.focus()
        }} />}
      </div>
    </StaffLayout>
  )
}

function Matches({ term, amounts, onNext }: { term: string; amounts?: number[]; onNext: () => void }) {
  const [matches] = useLookup<Participant[]>('/api/accounts?' + new URLSearchParams({ q: term }), 250)
  const [selected, setSelected] = useState<Participant>()
  return <>
    <div className="lg:col-start-1" aria-live="polite">
      {matches === undefined && 'Zoeken…'}
      {matches === null && <p role="alert">Zoeken mislukt. Probeer opnieuw.</p>}
      {matches?.length === 0 && 'Geen deelnemers gevonden.'}
      {!!matches?.length && <ul className="max-h-64 divide-y divide-outline overflow-y-auto rounded-lg border border-outline bg-white p-2 lg:max-h-[60dvh]">
        {matches.map(person => <li key={person.id}>
          <button type="button" aria-pressed={selected === person} onClick={() => setSelected(person)}
            className="my-1 grid w-full cursor-pointer gap-1 border-l-3 border-transparent p-3 text-left wrap-anywhere hover:bg-stone-50 aria-pressed:border-primary aria-pressed:bg-green-50">
            <strong>{person.nickname}</strong>
            <span className="text-secondary">{person.name}</span>
            {selected === person && <span className="text-xs font-semibold text-primary">Geselecteerd</span>}
          </button>
        </li>)}
      </ul>}
    </div>
    {selected !== undefined && <div className="grid min-w-0 gap-4 wrap-anywhere lg:col-start-2 lg:row-start-1 lg:row-span-2" aria-live="polite">
      <ParticipantDetail key={selected.id} id={selected.id} amounts={amounts} onNext={onNext} />
    </div>}
  </>
}

function ParticipantDetail({ id, amounts, onNext }: { id: number; amounts?: number[]; onNext: () => void }) {
  const path = `/api/accounts/${id}`
  const [detail, setDetail] = useLookup<Detail>(path)
  if (detail === undefined) return <p>Deelnemer laden…</p>
  if (!detail) return <p role="alert">Deelnemer niet beschikbaar. Pas je zoekopdracht aan.</p>
  const { account, orders } = detail

  return <>
    <div className="flex flex-wrap items-center justify-between gap-2">
      <div>
        <h2 className="text-2xl font-extrabold">{account.name}</h2>
        <p className="mt-1 text-secondary">{account.nickname}</p>
      </div>
      <strong className={account.isActive ? 'text-primary' : 'text-danger'}>{account.isActive ? 'Actief' : 'Niet actief'}</strong>
    </div>
    <div className={panel + ' flex flex-wrap items-center justify-between gap-2'}>
      Huidig tegoed <strong className="text-xl">{price(account.balanceCoins)}</strong>
    </div>
    {account.isActive && <section className={panel}>
      <TopUp account={account} amounts={amounts} onNext={onNext}
        refresh={async () => {
          const updated = await api<Detail>(path)
          setDetail(updated)
          return updated.account.balanceCoins
        }} />
    </section>}
    <section className={panel}>
      <h3 className="text-base font-bold">Open bestellingen</h3>
      {!orders.length && <p className="mt-3 text-secondary">Geen open bestellingen.</p>}
      <ul className="divide-y divide-outline">
        {orders.map(part => <li className={row} key={part.id}>
          <span><strong>#{String(part.number).padStart(3, '0')}{part.partCount > 1 && `-${part.sequence}`}</strong>
            {part.itemName && ` · ${part.quantity}× ${part.itemName}`}</span>
          <strong className={part.status === 'Klaar' ? 'text-primary' : ''}>{part.status}</strong>
        </li>)}
      </ul>
    </section>
    <section className={panel}>
      <h3 className="text-base font-bold">Recente transacties</h3>
      {!account.transactions.length && <p className="mt-3 text-secondary">Geen transacties.</p>}
      <ul className="divide-y divide-outline">
        {account.transactions.map(entry => <li className={row} key={entry.id}>
          <span>{entry.type} <time className="block text-secondary xl:inline" dateTime={entry.occurredAt}>{timestamp.format(new Date(entry.occurredAt))}</time></span>
          <strong className="whitespace-nowrap tabular-nums">{entry.amountCoins > 0 ? '+' : '−'} {price(Math.abs(entry.amountCoins))}</strong>
        </li>)}
      </ul>
    </section>
  </>
}
