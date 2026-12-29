import { useRef, useState } from 'react'
import { api, ApiError } from '../../api'
import { failure, primary, secondary } from '../menu-management/menu'
import { preparationActions, type Ticket } from './board'

export default function TicketActions({ part, refresh }: { part: Ticket; refresh: () => Promise<void> }) {
  const dialog = useRef<HTMLDialogElement>(null)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState('')
  const [reason, setReason] = useState('')
  const actions = preparationActions(part)
  const pending = part.requestId != null
  if (!actions.length && !pending) return null

  async function submit(path: string, data: object) {
    setBusy(true)
    setError('')
    try {
      await api(path, 'POST', data)
      dialog.current?.close()
    } catch (e) {
      setError(e instanceof ApiError && e.body && typeof e.body === 'object' && 'message' in e.body ? String(e.body.message) : failure(e))
    } finally {
      await refresh()
      setBusy(false)
    }
  }

  function decide(approve: boolean) {
    return submit('/api/order-cancellations/' + part.id + '/decision', {
      requestId: part.requestId, approve, reason: approve ? reason.trim() : null,
    })
  }

  return (
    <fieldset disabled={busy} className="grid gap-2 border-t border-outline px-4 py-3 text-sm">
      {actions.map(({ label, next }) =>
        <button key={next} className={label === 'Ongedaan maken' ? secondary : primary}
          onClick={() => submit('/api/kitchen/orders/' + part.id + '/status', { status: next, revision: part.revision })}>
          {label}
        </button>)}
      {part.status === 'Nieuw' && <>
        {pending && <p className="font-bold text-danger">Annulatie aangevraagd</p>}
        <button className={pending ? primary : 'cursor-pointer py-2 font-semibold text-danger hover:underline'}
          onClick={() => { setError(''); dialog.current?.showModal() }}>
          {pending ? 'Goedkeuren' : 'Annuleren'}
        </button>
        {pending && <button className={secondary} onClick={() => decide(false)}>Weigeren</button>}
        <dialog ref={dialog} aria-label="Annulatie bevestigen" className="m-auto w-96 max-w-[92vw] rounded-md p-6 text-ink backdrop:bg-black/50"
          onClose={() => { setReason(''); setError('') }}>
          <form className="grid gap-4" onSubmit={event => { event.preventDefault(); if (reason.trim()) void decide(true) }}>
            <h3 className="text-xl font-extrabold">#{part.number} · Deel {part.sequence} annuleren?</h3>
            <p>{part.quantity} × {part.itemName} wordt terugbetaald. De klant ziet de reden.</p>
            <label className="grid gap-2 font-semibold">Reden
              <textarea required maxLength={200} value={reason} onChange={event => setReason(event.target.value)}
                className="rounded border border-field p-3 font-normal" />
            </label>
            {error && <p role="alert" className="text-danger">{error}</p>}
            <button disabled={!reason.trim()} className="cursor-pointer rounded bg-danger p-3 font-bold text-white disabled:opacity-50">Annuleren en terugbetalen</button>
            <button type="button" className={secondary} onClick={() => dialog.current?.close()}>Terug</button>
          </form>
        </dialog>
      </>}
      {error && <p role="alert" className="text-danger">{error}</p>}
    </fieldset>
  )
}
