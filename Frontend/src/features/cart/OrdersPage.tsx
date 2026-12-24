import { Link } from 'react-router'
import { coins } from '../menu/menu'
import PartStatus from './PartStatus'
import { useOrders, type Order } from './useOrders'

const placed = new Intl.DateTimeFormat('nl-BE', {
  timeZone: 'Europe/Brussels', day: 'numeric', month: 'short', hour: '2-digit', minute: '2-digit',
})
const panel = 'rounded-lg border border-outline bg-white p-5'
const active = (order: Order) => order.parts.some(part => part.status !== 'Afgehaald' && part.status !== 'Geannuleerd')

function OrderList({ title, orders }: { title: string; orders: Order[] }) {
  if (!orders.length) return null
  return <section className={panel}>
    <h2 className="text-lg font-bold">{title}</h2>
    <div className="divide-y divide-outline">
      {orders.map(order => <article key={order.id} className="grid gap-3 py-5 last:pb-0">
        <div className="flex flex-wrap justify-between gap-2 font-bold">
          <Link className="text-primary underline underline-offset-4" to={`/bestellingen/${order.id}`}>
            Bestelling #{String(order.number).padStart(3, '0')}
          </Link>
          <span>{coins(order.totalCoins * 100)}</span>
        </div>
        <time className="text-xs text-secondary" dateTime={order.placedAt}>{placed.format(new Date(order.placedAt))}</time>
        {order.parts.map(part => <div key={part.id} className="grid gap-1">
          <p className="text-sm wrap-anywhere">{order.parts.length > 1 && <strong>#{part.pickupNumber} · </strong>}
            {part.quantity}× {part.itemName}</p>
          <PartStatus part={part} />
        </div>)}
      </article>)}
    </div>
  </section>
}

export default function OrdersPage() {
  const { orders, failed, refresh } = useOrders()
  return <main className="min-h-[calc(100dvh-67px)] bg-stone-100">
    <div className="mx-auto grid max-w-5xl items-start gap-5 px-5 py-6 md:grid-cols-[2fr_1fr] md:px-6 md:py-9">
      <h1 className="text-2xl font-extrabold md:col-span-2 md:text-3xl">Mijn bestellingen</h1>
      <div className="grid min-w-0 gap-5">
        {failed && <p role="alert" className="text-danger">Je bestellingen konden niet worden bijgewerkt. <button className="underline" onClick={refresh}>Opnieuw proberen</button></p>}
        {!orders && !failed && <p>Bestellingen laden…</p>}
        {orders?.length === 0 && <p>Je hebt nog geen bestellingen.</p>}
        {orders && <>
          <OrderList title="Actief" orders={orders.filter(active)} />
          <OrderList title="Eerder" orders={orders.filter(order => !active(order))} />
        </>}
      </div>
      <aside className={panel}>
        <h2 className="text-lg font-bold">Afhalen</h2>
        <p className="my-3 text-sm text-secondary">Noem aan de balie het nummer van de bestelling die klaar is.</p>
        <Link to="/menu" className="font-bold text-primary">Terug naar menu</Link>
      </aside>
    </div>
  </main>
}
