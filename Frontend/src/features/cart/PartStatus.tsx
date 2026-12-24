import { time } from './time'
import type { Part } from './useOrders'

export default function PartStatus({ part }: { part: Part }) {
  const ready = part.status === 'Klaar'
  const cancelled = part.status === 'Geannuleerd'
  return <div role="status" aria-atomic="true" className={ready
    ? 'flex flex-wrap items-center justify-between gap-2 rounded bg-primary px-4 py-3 text-lg font-extrabold text-white'
    : 'text-sm font-semibold text-secondary'}>
    {ready ? `#${part.pickupNumber} · Klaar` : part.status}
    {cancelled && part.cancellation?.reason && ` · ${part.cancellation.reason}`}
    {!cancelled && part.status !== 'Afgehaald' && part.pickupAt && <time dateTime={part.pickupAt} className="whitespace-nowrap">{ready ? 'Afhalen ' : ' · '}{time(part.pickupAt)}</time>}
  </div>
}
