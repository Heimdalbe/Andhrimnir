import { useState } from 'react'
import type { OptionChoice } from '../menu/menu'

export type CartLine = { itemId: number; options: OptionChoice[]; quantity: number }
export const lineKey = (line: CartLine) => JSON.stringify([line.itemId, ...line.options.map(option => [option.groupId, option.optionId])])

function readCart(key: string): CartLine[] {
  try {
    const data: unknown = JSON.parse(localStorage.getItem(key) ?? '[]')
    if (!Array.isArray(data)) return []
    return data.filter((line): line is CartLine => Number.isSafeInteger(line?.itemId) &&
      Number.isSafeInteger(line?.quantity) && line.quantity > 0 && Array.isArray(line.options) &&
      line.options.every((choice: OptionChoice) => Number.isSafeInteger(choice?.groupId) && Number.isSafeInteger(choice?.optionId)))
  } catch {
    return []
  }
}

export function useCart(userId: number) {
  const key = `andhrimnir.cart.${userId}`
  const [lines, setLines] = useState(() => readCart(key))

  function save(next: CartLine[]) {
    localStorage.setItem(key, JSON.stringify(next))
    setLines(next)
  }

  function add(line: CartLine) {
    const selected = { ...line, options: [...line.options].sort((a, b) => a.groupId - b.groupId || a.optionId - b.optionId) }
    const match = lines.find(value => lineKey(value) === lineKey(selected))
    save(match ? lines.map(value => value === match ? { ...value, quantity: value.quantity + selected.quantity } : value) : [...lines, selected])
  }

  return { lines, add, save }
}
