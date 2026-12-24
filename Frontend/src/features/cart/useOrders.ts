import { useCallback, useEffect, useRef, useState } from 'react'
import { api } from '../../api'
import { useUpdates } from '../../realtime'

export type Part = {
  id: number; pickupNumber: string; status: string; itemName: string; quantity: number
  unitPrice: number; pickupAt: string | null; slotStart: string | null
  options: { name: string }[]
  cancellation: { status: string; reason: string | null } | null
}
export type Order = { id: number; number: number; placedAt: string; totalCoins: number; tableNumber: string | null; parts: Part[] }

export function useOrders(id?: string) {
  const [orders, setOrders] = useState<Order[]>()
  const [failed, setFailed] = useState(false)
  const request = useRef<symbol | undefined>(undefined)
  const ready = useRef<Set<number> | undefined>(undefined)

  const refresh = useCallback(async () => {
    const current = Symbol()
    request.current = current
    try {
      const data = id ? [await api<Order>(`/api/orders/${id}`)] : await api<Order[]>('/api/orders')
      if (current !== request.current) return
      setFailed(false)
      setOrders(data)
      const parts = data.flatMap(order => order.parts).filter(part => part.status === 'Klaar')
      const previous = ready.current
      ready.current = new Set(parts.map(part => part.id))
      if (previous) {
        const added = parts.filter(part => !previous.has(part.id))
        if (added.length) navigator.vibrate?.(added.flatMap(() => [200, 100]))
      }
    } catch {
      if (current === request.current) setFailed(true)
    }
  }, [id])

  useEffect(() => {
    void Promise.resolve().then(refresh)
    const offline = () => setFailed(true)
    window.addEventListener('offline', offline)
    window.addEventListener('online', refresh)
    return () => {
      request.current = undefined
      window.removeEventListener('offline', offline)
      window.removeEventListener('online', refresh)
    }
  }, [refresh])
  useUpdates('/hubs/order-updates', 'OrdersChanged', refresh)
  return { orders, failed, refresh }
}
