import { useEffect, useState } from 'react'
import { api } from '../../api'

type Transaction = {
  id: number
  type: string
  amountCoins: number
  occurredAt: string
  orderId: number | null
}

type Wallet = { balanceCoins: number; transactions: Transaction[] }

export function useWallet(enabled = true) {
  const [wallet, setWallet] = useState<Wallet | null>()

  useEffect(() => {
    if (!enabled) return
    let active = true
    let pending = false
    let timer: ReturnType<typeof setTimeout>

    async function refresh() {
      clearTimeout(timer)
      if (document.hidden || pending) return
      pending = true
      try {
        const data = await api<Wallet>('/api/wallet')
        if (active) setWallet(data)
      } catch {
        if (active) setWallet(null)
      } finally {
        pending = false
        if (active && !document.hidden) timer = setTimeout(refresh, 3000)
      }
    }

    void refresh()
    document.addEventListener('visibilitychange', refresh)
    return () => {
      active = false
      clearTimeout(timer)
      document.removeEventListener('visibilitychange', refresh)
    }
  }, [enabled])

  return wallet
}
