export const stages = ['Nieuw', 'Bezig', 'Klaar', 'Afgehaald'] as const

export type Ticket = {
  id: number
  revision: number
  requestId: number | null
  orderId: number
  number: number
  sequence: number
  partCount: number
  nickname: string
  tableNumber: string | null
  note: string | null
  slotStart: string | null
  pickupAt: string | null
  status: typeof stages[number]
  itemName: string | null
  quantity: number
  hasDevice: boolean
  preparationMinutes: number | null
  options: string[]
}

export function overdue({ status, pickupAt }: Pick<Ticket, 'status' | 'pickupAt'>, now: number) {
  return (status === 'Nieuw' || status === 'Bezig') && !!pickupAt && Date.parse(pickupAt) < now
}

export function preparationTotals(parts: Pick<Ticket, 'orderId' | 'quantity' | 'preparationMinutes'>[]) {
  const totals = new Map<number, number>()
  for (const { orderId, quantity, preparationMinutes } of parts) {
    totals.set(orderId, (totals.get(orderId) ?? 0) + quantity * (preparationMinutes ?? 0))
  }
  return totals
}

export function preparationActions({ status, slotStart, requestId }: Pick<Ticket, 'status' | 'slotStart' | 'requestId'>) {
  if (requestId != null) return []
  if (status === 'Nieuw') return [{ label: 'Starten', next: 'Bezig' }]
  if (status === 'Bezig') return [{ label: 'Klaar melden', next: 'Klaar' }, { label: 'Ongedaan maken', next: 'Nieuw' }]
  if (status === 'Klaar' && slotStart) return [{ label: 'Ongedaan maken', next: 'Bezig' }]
  return []
}
