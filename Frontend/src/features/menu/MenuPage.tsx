import { useCallback, useEffect, useState } from 'react'
import { Link } from 'react-router'
import plusIcon from '../../assets/icons/plus.svg'
import { api } from '../../api'
import { useUpdates } from '../../realtime'
import { useSession } from '../session/SessionContext'
import { useCart } from '../cart/cart'
import { cents, coins } from './menu'
import type { Category, MenuItem, OptionChoice } from './menu'

const allergenName = (value: string) => value === 'GlutenbevattendeGranen' ? 'Gluten' : value === 'ZwaveldioxideEnSulfieten' ? 'Zwaveldioxide en sulfieten' : value

const button = 'min-h-12 cursor-pointer rounded-full bg-primary px-5 text-sm font-bold text-white disabled:opacity-50'

function useMenu() {
  const [categories, setCategories] = useState<Category[]>()
  const [failed, setFailed] = useState(false)
  const { refresh: refreshSession } = useSession()
  const refresh = useCallback(() => {
    void api<Category[]>('/api/menu').then(data => {
      setCategories(data)
      setFailed(false)
    }).catch(() => {
      setFailed(true)
      void refreshSession().catch(() => undefined)
    })
  }, [refreshSession])
  useEffect(refresh, [refresh])
  useUpdates('/hubs/menu-updates', 'MenuChanged', refresh)
  return { categories, failed, refresh }
}

function Product({ item, close, userId }: { item: MenuItem; close: () => void; userId: number }) {
  const [selected, setSelected] = useState<OptionChoice[]>([])
  const [quantity, setQuantity] = useState(1)
  const [busy, setBusy] = useState(false)
  const [message, setMessage] = useState('')
  const cart = useCart(userId)
  const extra = selected.reduce((total, selection) => {
    const option = item.optionGroups.find(group => group.id === selection.groupId)?.options.find(value => value.id === selection.optionId)
    return total + cents(option?.surcharge ?? 0)
  }, 0)
  const unavailable = item.isSoldOut || item.isPaused
  const optionsAvailable = selected.every(selection => item.optionGroups.find(group => group.id === selection.groupId)
    ?.options.some(option => option.id === selection.optionId && !option.isSoldOut && (option.currentStock === null || option.currentStock >= quantity)))

  async function add() {
    setBusy(true)
    try {
      await api(`/api/menu/items/${item.id}/option-quote`, 'POST', { selections: selected })
      cart.add({ itemId: item.id, options: selected, quantity })
      setMessage('Toegevoegd aan je mandje.')
    } catch {
      setMessage('Deze keuze is gewijzigd of niet meer beschikbaar. Controleer je opties.')
    } finally {
      setBusy(false)
    }
  }

  return (
    <main className="mx-auto grid max-w-2xl gap-5 px-6 py-6">
      <button onClick={close} className="w-fit cursor-pointer font-semibold text-primary">← Terug naar menu</button>
      {item.photoUrl && <div className="grid h-32 place-items-center bg-[#f4f6f3]">
        <img src={item.photoUrl} alt={item.name} className="size-24 rounded-sm object-cover" />
      </div>}
      <div>
        <h1 className="text-2xl font-extrabold">{item.name}</h1>
        <p className="mt-2 text-sm text-secondary">{item.description}</p>
      </div>
      <p className="font-bold text-primary">{coins(cents(item.price))}</p>
      <p className="text-sm">Allergenen: {item.allergens.map(allergenName).join(', ') || 'Geen opgegeven'}</p>
      {item.optionGroups.map(group => {
        const chosen = selected.filter(option => option.groupId === group.id)
        return <fieldset key={group.id} className="grid gap-3 border-t border-outline pt-4">
          <legend className="pr-3 font-bold">{group.name}</legend>
          <p className="text-xs text-secondary">Kies maximaal {group.maxSelections}</p>
          {group.options.map(option => {
            const checked = chosen.some(choice => choice.optionId === option.id)
            return <label key={option.id} className="flex items-center gap-3 text-sm">
              <input type="checkbox" checked={checked} disabled={!checked && (option.isSoldOut || chosen.length >= group.maxSelections)}
                onChange={() => setSelected(checked
                  ? selected.filter(value => value.groupId !== group.id || value.optionId !== option.id)
                  : [...selected, { groupId: group.id, optionId: option.id }])} />
              <span className="grow">{option.name}{option.isSoldOut && ' · Uitverkocht'}</span>
              <span>{coins(cents(option.surcharge))}</span>
            </label>
          })}
        </fieldset>
      })}
      <div className="flex items-center justify-between border-t border-outline pt-4">
        <span className="font-semibold">Aantal</span>
        <div className="flex items-center gap-3">
          <button aria-label="Aantal verminderen" disabled={quantity <= 1} className="grid size-10 cursor-pointer place-items-center rounded-full border border-outline disabled:opacity-40" onClick={() => setQuantity(quantity - 1)}>−</button>
          <span>{quantity}</span>
          <button aria-label="Aantal verhogen" disabled={quantity >= item.currentStock} className="grid size-10 cursor-pointer place-items-center rounded-full border border-outline disabled:opacity-40" onClick={() => setQuantity(quantity + 1)}>+</button>
        </div>
      </div>
      {unavailable && <p className="text-sm text-secondary">{item.isPaused ? 'Tijdelijk niet beschikbaar' : 'Uitverkocht'}</p>}
      {message && <p role="status" className="text-sm">{message} <Link to="/mandje" className="font-semibold text-primary">Bekijk mandje</Link></p>}
      <button className={button} disabled={busy || unavailable || !optionsAvailable || quantity > item.currentStock} onClick={() => void add()}>
        Voeg toe · {coins((cents(item.price) + extra) * quantity)}
      </button>
    </main>
  )
}

function CartLink({ userId }: { userId: number }) {
  const { lines } = useCart(userId)
  const quantity = lines.reduce((sum, line) => sum + line.quantity, 0)
  if (!quantity) return null
  return <div className="fixed inset-x-0 bottom-17 z-10 border-t border-outline bg-white px-6 py-3 md:static md:border-0 md:px-0">
    <Link to="/mandje" className={`${button} grid place-items-center`}>Bekijk mandje · {quantity} {quantity === 1 ? 'item' : 'items'}</Link>
  </div>
}

export default function MenuPage() {
  const { session } = useSession()
  const { categories, failed, refresh } = useMenu()
  const [activeCategory, setActiveCategory] = useState<number>()
  const [query, setQuery] = useState('')
  const [productId, setProductId] = useState<number>()
  const category = categories?.find(value => value.id === activeCategory) ?? categories?.[0]
  const product = categories?.flatMap(value => value.items).find(item => item.id === productId)
  const items = category?.items.filter(item => `${item.name} ${item.description ?? ''}`.toLowerCase().includes(query.toLowerCase().trim()))
  const table = sessionStorage.getItem('andhrimnir.table')

  if (product && session) return <Product key={product.id} item={product} close={() => setProductId(undefined)} userId={session.userId} />

  return (
    <main className="mx-auto max-w-4xl px-6 pt-6 pb-26 md:pb-6">
      <h1 className="text-2xl font-extrabold">Menu</h1>
      <div className="mt-2 flex justify-between gap-3 text-sm text-secondary">
        <p>Afhalen aan de balie</p>
        {table && <Link to={`/tafelnummer?${new URLSearchParams({ tafel: table })}`}>Tafel {table}</Link>}
      </div>
      {failed && <p role="alert" className="mt-4 text-sm text-danger">Menu niet beschikbaar. <button onClick={refresh} className="underline">Probeer opnieuw</button></p>}
      {!categories && !failed && <p role="status" className="mt-6">Menu laden…</p>}
      <div className="mt-5 flex flex-wrap gap-2" aria-label="Categorieën">
        {categories?.map(value => <button key={value.id} onClick={() => setActiveCategory(value.id)} aria-pressed={value === category}
          className={`min-h-11 cursor-pointer border-b-2 px-3 text-sm ${value === category ? 'border-accent font-bold' : 'border-outline'}`}>{value.name}</button>)}
      </div>
      {categories && <input aria-label="Zoek in het menu" placeholder="Zoek in het menu" className="mt-4 h-12 w-full rounded-sm border border-field px-4 text-sm"
        type="search" value={query} onChange={(event) => setQuery(event.target.value)} />}
      <ul className="mt-4 divide-y divide-outline">
        {items?.map(item => <li key={item.id} className={`flex items-center gap-4 py-5 ${item.isPaused || item.isSoldOut ? 'text-secondary' : ''}`}>
          {item.photoUrl && <img src={item.photoUrl} alt="" className="size-12 shrink-0 rounded-sm object-cover" loading="lazy" />}
          <div className="min-w-0 grow">
            <h2 className="font-bold">{item.name}</h2>
            <p className="text-sm text-secondary">{item.description}</p>
            <p className="mt-1 text-xs">{item.allergens.map(allergenName).join(' · ')}</p>
            <p className="mt-2 font-semibold">{coins(cents(item.price))}</p>
            {item.isPaused || item.isSoldOut ? <p className="text-sm">{item.isPaused ? 'Tijdelijk niet beschikbaar' : 'Uitverkocht'}</p> : null}
          </div>
          <button aria-label={`Bekijk ${item.name}`} onClick={() => setProductId(item.id)}
            className="grid size-10 shrink-0 cursor-pointer place-items-center rounded-full border border-outline text-xl leading-none"><img src={plusIcon} alt="" /></button>
        </li>)}
      </ul>
      {session && <CartLink key={session.userId} userId={session.userId} />}
      {items?.length === 0 && <p className="mt-4 text-sm text-secondary">Geen producten gevonden.</p>}
    </main>
  )
}
