import { useRef, useState } from 'react'
import { api, ApiError } from '../../api'
import { price, primary, secondary } from '../menu-management/menu'
import { useSession } from '../session/SessionContext'

type Props = {
  account: { id: number; name: string; nickname: string }
  amounts?: number[]
  refresh: () => Promise<number>
  onNext: () => void
}

export default function TopUp({ account, amounts, refresh, onNext }: Props) {
  const { session } = useSession()
  const dialog = useRef<HTMLDialogElement>(null)
  const [amount, setAmount] = useState<number>()
  const [method, setMethod] = useState<'Cash' | 'Kaart'>()
  const [received, setReceived] = useState(false)
  const [busy, setBusy] = useState(false)
  const [message, setMessage] = useState('')
  const [posted, setPosted] = useState<'saved' | 'refreshed'>()

  async function confirm() {
    if (!received || !amount || !method || busy || posted || message) return
    setBusy(true)
    try {
      await api(`/api/wallet/${account.id}/top-ups`, 'POST', { amountCoins: amount, paymentMethod: method })
      setPosted('saved')
      const balance = await refresh().catch(() => null)
      if (balance !== null) setPosted('refreshed')
      setMessage(balance === null ? 'Saldo niet beschikbaar. Open het account opnieuw.' :
        `${account.nickname} heeft nu ${price(balance)} tegoed.`)
    } catch (error) {
      setMessage(error instanceof ApiError && error.status < 500
        ? 'Oplading geweigerd. Controleer het account en het bedrag.'
        : 'Oplading niet bevestigd. Controleer de transacties voor je opnieuw oplaadt.')
    } finally {
      setBusy(false)
    }
  }

  return <>
    <h3 className="text-base font-bold">Tegoed opladen</h3>
    {amounts?.length ? <div className="mt-3 grid gap-3">
      <div role="group" aria-label="Bedrag" className="flex flex-wrap gap-2">
        {amounts.map(value => <button key={value} aria-pressed={amount === value}
          className={amount === value ? primary : secondary} onClick={() => setAmount(value)}>HMDL {value}</button>)}
      </div>
      <div role="group" aria-label="Betaalwijze" className="flex gap-2">
        {(['Cash', 'Kaart'] as const).map(value => <button key={value} aria-pressed={method === value}
          className={method === value ? primary : secondary} onClick={() => setMethod(value)}>{value}</button>)}
      </div>
      <button className={primary} disabled={!amount || !method} onClick={() => dialog.current?.showModal()}>Controleer oplading</button>
    </div> : <p role="status">Oplaadbedragen niet beschikbaar.</p>}
    <dialog ref={dialog} aria-labelledby="top-up-title" className="m-auto w-[min(500px,92vw)] rounded-lg p-6 text-ink backdrop:bg-black/50"
      onCancel={event => { if (busy) event.preventDefault() }}
      onClose={() => {
        setReceived(false)
        if (message && (posted !== 'refreshed' || dialog.current?.returnValue !== 'account')) onNext()
        if (posted) {
          setPosted(undefined)
          setAmount(undefined)
          setMethod(undefined)
          setMessage('')
        }
      }}>
      <h2 id="top-up-title" className="text-xl font-extrabold">{posted ? 'Oplading voltooid' : 'Oplading controleren'}</h2>
      <p className="mt-4 font-bold">{account.name} · {account.nickname}</p>
      <p className="my-4 border-y border-outline py-4 text-lg font-bold">{amount && price(amount)} · {method}</p>
      {message ? <p role="status">{message}</p> : !posted && <label className="flex items-center gap-3 font-semibold">
        <input type="checkbox" className="size-5 accent-primary" checked={received} disabled={busy}
          onChange={event => setReceived(event.target.checked)} />
        Ik heb de {method === 'Cash' ? 'cashbetaling' : 'kaartbetaling'} ontvangen
      </label>}
      <p className="mt-3 text-secondary">Kassamedewerker · {session?.displayName}</p>
      <div className="mt-6 flex flex-wrap justify-end gap-2">
        <button className={secondary} disabled={busy} onClick={() => dialog.current?.close(message ? 'next' : 'back')}>{message ? 'Volgende deelnemer' : 'Terug'}</button>
        {posted === 'refreshed' && <button className={primary} onClick={() => dialog.current?.close('account')}>Account bekijken</button>}
        {!message && <button className={primary} disabled={!received || busy} onClick={confirm}>
          {busy ? 'Bezig…' : 'Bevestig oplading'}
        </button>}
      </div>
    </dialog>
  </>
}
