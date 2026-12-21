import { useEffect, useRef, useState } from 'react'
import { Link } from 'react-router'
import { api } from '../../api'
import type { Device } from '../devices/DevicesPage'
import { useSession } from '../session/SessionContext'
import StaffLayout from '../staff/StaffLayout'
import { failure, panel, primary, secondary, type Category, type Item, type Option } from './menu'

async function readStock(admin: boolean) {
  const [categories, devices, allOptions] = await Promise.all([
    api<Category[]>('/api/menu'),
    api<Device[]>('/api/devices'),
    admin ? api<Option[]>('/api/menu/options') : [],
  ])
  const items = categories.flatMap(category => category.items)
  const options = new Map<number, Option>()
  for (const item of items) {
    for (const group of item.optionGroups) {
      for (const option of group.options) options.set(option.id, option)
    }
  }
  for (const option of allOptions) options.set(option.id, option)
  return { items, devices, options: [...options.values()].sort((a, b) => a.name.localeCompare(b.name, 'nl-BE')) }
}

function status(item: Item) {
  if (!item.isActive) return 'Inactief'
  if (item.isPaused) return 'Gepauzeerd'
  return item.currentStock ? 'Beschikbaar' : 'Uitverkocht'
}

const cell = 'px-4 py-3'
const table = 'w-full text-left'
const header = 'bg-[#f4f5f2] text-xs text-secondary'
const row = 'border-t border-outline'

export default function KitchenStockPage() {
  const { session } = useSession()
  const admin = session?.roles.includes('Beheer') ?? false
  const [stock, setStock] = useState<Awaited<ReturnType<typeof readStock>>>()
  const [pending, setPending] = useState<Item>()
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState('')
  const [message, setMessage] = useState('')
  const dialog = useRef<HTMLDialogElement>(null)

  useEffect(() => {
    let active = true
    readStock(admin).then(result => {
      if (active) setStock(result)
    }).catch(() => {
      if (active) setError('Voorraad laden mislukt. Vernieuw de pagina.')
    })
    return () => { active = false }
  }, [admin])

  async function changePause(item: Item) {
    if (busy) return
    const isPaused = !item.isPaused
    setBusy(true)
    setError('')
    setMessage('')
    try {
      await api('/api/menu/items/' + item.id + '/pause', 'PUT', { isPaused })
      setStock(current => current && {
        ...current,
        items: current.items.map(value => value.id === item.id ? { ...value, isPaused } : value),
      })
      setMessage(item.name + (isPaused ? ' is gepauzeerd.' : ' is hervat.'))
    } catch (e) {
      setError(failure(e))
    } finally {
      setBusy(false)
    }
  }

  return <StaffLayout title="Voorraad & toestellen">
    <div className="grid gap-6 p-4 md:px-8 md:py-6">
      {error && <p role="alert" className="text-danger">{error}</p>}
      <p role="status" className="text-primary empty:hidden">{message}</p>
      {!stock && !error && <p>Voorraad laden…</p>}
      {stock && <div className="grid gap-6 xl:grid-cols-2">
        <section className={panel}>
          <h2 className="text-xl font-bold">Menu & voorraad</h2>
          <div className="overflow-x-auto rounded border border-outline">
            <table className={table}>
              <thead className={header}><tr>
                {['Item', 'Voorraad', 'Status', 'Toestel', 'Actie'].map(name => <th scope="col" className={cell} key={name}>{name}</th>)}
              </tr></thead>
              <tbody>
                {stock.items.length === 0 && <tr><td className={cell} colSpan={5}>Geen menu-items.</td></tr>}
                {stock.items.map(item => <tr key={item.id} className={row}>
                  <th scope="row" className={cell + ' font-medium'}>{item.name}</th>
                  <td className={cell}>{item.currentStock}</td>
                  <td className={cell}>{status(item)}</td>
                  <td className={cell}>{stock.devices.find(d => d.id === item.deviceId)?.name ?? 'Geen'}</td>
                  <td className={cell}>
                    <button className="cursor-pointer font-semibold text-primary hover:underline disabled:opacity-50"
                      disabled={busy || !item.isActive}
                      aria-label={item.name + (item.isPaused ? ' hervatten' : ' pauzeren')}
                      onClick={() => {
                        if (item.isPaused) void changePause(item)
                        else {
                          setPending(item)
                          dialog.current?.showModal()
                        }
                      }}>{item.isPaused ? 'Hervatten' : 'Pauzeren'}</button>
                  </td>
                </tr>)}
              </tbody>
            </table>
          </div>
          <Link className={secondary + ' inline-flex items-center justify-self-start'} to="/keuken/menu">Menu beheren</Link>
        </section>
        <div className="grid content-start gap-6">
          <section className={panel}>
            <h2 className="text-xl font-bold">Gedeelde opties</h2>
            <div className="overflow-x-auto rounded border border-outline">
              <table className={table}>
                <thead className={header}><tr>
                  {['Optie', 'Voorraad', 'Status'].map(name => <th scope="col" className={cell} key={name}>{name}</th>)}
                </tr></thead>
                <tbody>
                  {stock.options.length === 0 && <tr><td className={cell} colSpan={3}>Geen opties.</td></tr>}
                  {stock.options.map(option => <tr key={option.id} className={row}>
                    <th scope="row" className={cell + ' font-medium'}>{option.name}</th>
                    <td className={cell}>{option.currentStock ?? 'Onbeperkt'}</td>
                    <td className={cell}>{option.currentStock === 0 ? 'Uitverkocht' : 'Beschikbaar'}</td>
                  </tr>)}
                </tbody>
              </table>
            </div>
          </section>
          <section className={panel}>
            <h2 className="text-xl font-bold">Actieve toestellen</h2>
            <dl className="grid gap-2">
              {stock.devices.map(device => <div key={device.id} className="flex justify-between gap-4">
                <dt>{device.name}</dt><dd>{device.isActive ? device.count : 0}</dd>
              </div>)}
              {!stock.devices.length && <div><dt>Geen toestellen</dt><dd>0 actief</dd></div>}
            </dl>
            <Link className={primary + ' inline-flex items-center justify-center'} to="/keuken/capaciteit">Toestellen wijzigen</Link>
          </section>
        </div>
      </div>}
      <dialog ref={dialog} aria-labelledby="stock-pause-title"
        className="m-auto w-[min(540px,92vw)] rounded-lg border border-outline p-8 text-ink backdrop:bg-black/50">
        <h2 id="stock-pause-title" className="text-2xl font-extrabold">{pending?.name} pauzeren?</h2>
        <p className="mt-2 text-secondary">Nieuwe bestellingen kunnen dit product tijdelijk niet kiezen.</p>
        <p className="my-6 text-secondary">Bevestigde bestellingen blijven behouden. Het product blijft zichtbaar als tijdelijk niet beschikbaar.</p>
        <form method="dialog" className="flex flex-wrap gap-3">
          <button className={secondary}>Terug</button>
          <button className={primary} onClick={() => { if (pending) void changePause(pending) }}>Pauzeren</button>
        </form>
      </dialog>
    </div>
  </StaffLayout>
}
