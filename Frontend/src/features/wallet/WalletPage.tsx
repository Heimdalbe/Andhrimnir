import { coins } from '../menu/menu'
import { useWallet } from './useWallet'

const date = new Intl.DateTimeFormat('nl-BE', {
  day: 'numeric', month: 'short', hour: '2-digit', minute: '2-digit', timeZone: 'Europe/Brussels',
})

export default function WalletPage() {
  const wallet = useWallet()

  return (
    <main className="min-h-[calc(100dvh-67px)] bg-stone-100">
      <div className="mx-auto grid max-w-5xl items-start gap-5 px-5 py-6 md:grid-cols-[2fr_1fr] md:px-6 md:py-9">
        <h1 className="text-2xl font-extrabold md:col-span-2 md:text-3xl">Mijn tegoed</h1>
        {wallet === undefined && <p role="status">Tegoed laden…</p>}
        {wallet === null && <p role="alert" className="text-danger">Tegoed niet beschikbaar. We proberen opnieuw.</p>}
        {wallet && <>
          <section className="grid gap-3 rounded-lg border border-outline bg-white p-5 md:col-start-2 md:row-start-2">
            <h2 className="text-lg font-bold">Beschikbaar</h2>
            <p role="status" className="text-3xl font-extrabold">{coins(wallet.balanceCoins * 100)}</p>
            <p className="text-sm text-secondary">Laad je tegoed aan de kassa op met cash of kaart.</p>
            <details className="rounded-sm border border-outline p-3 text-sm">
              <summary className="cursor-pointer font-bold text-primary">Waar vind ik de kassa?</summary>
              <p className="mt-2">De kassa staat aan de ingang.</p>
            </details>
          </section>
          <section className="rounded-lg border border-outline bg-white p-5 md:col-start-1 md:row-start-2">
            <h2 className="text-lg font-bold">Transacties</h2>
            {!wallet.transactions.length && <p className="mt-3 text-sm text-secondary">Nog geen transacties.</p>}
            <ul className="divide-y divide-outline text-sm">
              {wallet.transactions.map(entry => (
                <li key={entry.id} className="flex items-center justify-between gap-3 py-4 last:pb-0">
                  <div>
                    {entry.type === 'Opladen' ? 'Opgeladen aan de kassa' : entry.type}
                    {entry.orderId !== null && ` #${String(entry.orderId).padStart(3, '0')}`}
                    <time className="block text-xs text-secondary md:inline md:text-sm" dateTime={entry.occurredAt}>
                      <span className="hidden md:inline"> · </span>{date.format(new Date(entry.occurredAt))}
                    </time>
                  </div>
                  <strong className="whitespace-nowrap tabular-nums">
                    {entry.amountCoins > 0 ? '+' : '−'} {coins(Math.abs(entry.amountCoins) * 100)}
                  </strong>
                </li>
              ))}
            </ul>
          </section>
        </>}
      </div>
    </main>
  )
}
