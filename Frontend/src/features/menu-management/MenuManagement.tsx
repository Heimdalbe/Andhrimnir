import { useEffect, useState, type SubmitEvent } from 'react'
import { api } from '../../api'
import { useSession } from '../session/SessionContext'
import StaffLayout from '../staff/StaffLayout'
import ItemForm from './ItemForm'
import { failure, field, loadMenu, panel, price, primary, secondary, type Category, type Group, type Item, type Menu, type Option } from './menu'

type Editor =
  | { kind: 'item'; item?: Item }
  | { kind: 'category'; value?: Category }
  | { kind: 'option'; value?: Option }
  | { kind: 'group'; item: Item; value?: Group }
  | { kind: 'stock'; path: string; value: Item | Option }

const link = 'cursor-pointer text-left font-semibold text-primary hover:underline'
const titles = { category: 'Categorie', option: 'Gedeelde optie', group: 'Optiegroep', stock: 'Voorraad aanvullen' }

export default function MenuManagement() {
  const { session } = useSession()
  const admin = session?.roles.includes('Beheer') ?? false
  const [menu, setMenu] = useState<Menu>()
  const [editor, setEditor] = useState<Editor>()
  const [view, setView] = useState<'items' | 'categories' | 'options'>('items')
  const [category, setCategory] = useState(0)
  const [search, setSearch] = useState('')
  const [selected, setSelected] = useState(0)
  const [message, setMessage] = useState('')
  const [error, setError] = useState('')
  const [busy, setBusy] = useState(false)

  useEffect(() => {
    let active = true
    loadMenu(admin).then(result => {
      if (active) setMenu(result)
    }).catch(() => {
      if (active) setError('Menu laden mislukt. Vernieuw de pagina.')
    })
    return () => { active = false }
  }, [admin])

  function edit(next?: Editor) {
    setMessage('')
    setError('')
    setEditor(next)
  }

  async function save(operation: () => Promise<string>) {
    if (busy) return
    setBusy(true)
    setError('')
    setMessage('')
    try {
      const result = await operation()
      setEditor(undefined)
      setMessage(result)
      try {
        const updated = await loadMenu(admin)
        setMenu(updated)
        if (editor?.kind === 'item') {
          setCategory(0)
          setSearch('')
        }
      } catch {
        setMenu(undefined)
        setError('Het menu kon niet opnieuw geladen worden. Vernieuw de pagina.')
      }
    } catch (e) {
      setError(e instanceof RangeError ? e.message : failure(e))
    } finally {
      setBusy(false)
    }
  }

  if (!menu) return <StaffLayout title="Menu & voorraad"><p role="status" className="p-6">{error || 'Menu laden…'}</p></StaffLayout>

  const items = menu.categories.flatMap(c => c.items)
  const visible = items.filter(i => (!category || category === i.categoryId) && i.name.toLowerCase().includes(search.trim().toLowerCase()))
  const item = visible.find(i => i.id === selected) ?? visible[0]
  const title = editor?.kind === 'item' ? (editor.item ? editor.item.name + ' bewerken' : 'Nieuw menu-item')
    : editor ? titles[editor.kind] : view === 'options' ? 'Opties & gedeelde voorraad' : view === 'categories' ? 'Categorieën' : 'Menu & voorraad'

  function remove(path: string, name: string) {
    if (window.confirm(name + ' verwijderen?')) void save(async () => {
      await api('/api/menu/' + path, 'DELETE')
      if (path.startsWith('categories/')) setCategory(0)
      return 'Verwijderd.'
    })
  }

  function submit(e: SubmitEvent<HTMLFormElement>) {
    e.preventDefault()
    if (!editor || editor.kind === 'item') return
    const data = new FormData(e.currentTarget)
    const name = data.get('name')
    void save(async () => {
      if (editor.kind === 'stock') {
        await api('/api/menu/' + editor.path + '/restock', 'POST', { quantity: Number(data.get('quantity')) })
        return 'Voorraad aangevuld.'
      }
      const path = editor.kind === 'category' ? 'categories' : editor.kind === 'option' ? 'options' : 'items/' + editor.item.id + '/option-groups'
      const body = editor.kind === 'category' ? { name, sortOrder: Number(data.get('order')) }
        : editor.kind === 'option' ? { name, surcharge: Number(data.get('surcharge')), initialStock: data.get('stock') ? Number(data.get('stock')) : null }
        : { name, maxSelections: Number(data.get('max')), optionIds: data.getAll('option').map(Number) }
      if (editor.kind === 'group' && Number(data.get('max')) > data.getAll('option').length) {
        throw new RangeError('Kies minstens zoveel opties als het maximum aantal keuzes.')
      }
      const id = editor.value?.id
      await api('/api/menu/' + path + (id ? '/' + id : ''), id ? 'PUT' : 'POST', body)
      return 'Opgeslagen.'
    })
  }

  return <StaffLayout title={title}>
    <fieldset disabled={busy} className="grid min-w-0 gap-6 p-4 md:px-8 md:py-6">
      {error && <p role="alert" className="text-danger">{error}</p>}
      <div role="status" className="text-primary empty:hidden">{busy ? 'Opslaan…' : message}</div>
      {editor?.kind === 'item' ? <ItemForm menu={menu} item={editor.item} categoryId={category} cancel={() => edit()} save={save} selectItem={setSelected} />
        : editor ? <form onSubmit={submit} className={panel + ' max-w-xl font-semibold'}>
          {editor.kind !== 'stock' && <label>Naam<input className={field} name="name" required maxLength={255} defaultValue={editor.value?.name} /></label>}
          {editor.kind === 'category' && <label>Volgorde<input className={field} name="order" type="number" required min="0" defaultValue={editor.value?.sortOrder ?? menu.categories.length} /></label>}
          {editor.kind === 'stock' && <label>{editor.value.name} · aantal toevoegen<input className={field} name="quantity" type="number" required min="1" /></label>}
          {editor.kind === 'option' && <>
            <label>Meerprijs in HMDL<input className={field} name="surcharge" type="number" min="0" step="0.01" required defaultValue={editor.value?.surcharge ?? 0} /></label>
            {!editor.value && <label>Beginvoorraad (leeg voor onbeperkt)<input className={field} name="stock" type="number" min="0" /></label>}
          </>}
          {editor.kind === 'group' && <>
            <label>Maximaal aantal keuzes<input className={field} name="max" type="number" required min="1" max={menu.options.length} defaultValue={editor.value?.maxSelections ?? 1} /></label>
            {menu.options.map(o => <label key={o.id}><input type="checkbox" name="option" value={o.id} defaultChecked={editor.value?.options.some(v => v.id === o.id)} /> {o.name} · {price(o.surcharge)}</label>)}
          </>}
          <div className="flex gap-3"><button type="button" className={secondary} onClick={() => edit()}>Annuleren</button><button className={primary}>Opslaan</button></div>
        </form> : view === 'items' ? <>
          <div className="flex flex-wrap items-end gap-3">
            <label className="grow font-semibold">Zoek item<input className={field} type="search" value={search} onChange={e => setSearch(e.target.value)} /></label>
            <select className={secondary} aria-label="Categorie" value={category} onChange={e => setCategory(Number(e.target.value))}>
              <option value="0">Alle categorieën</option>
              {menu.categories.map(c => <option key={c.id} value={c.id}>{c.name}</option>)}
            </select>
            <button className={secondary} onClick={() => setView('categories')}>Categorieën beheren</button>
            {admin && <button className={secondary} onClick={() => setView('options')}>Opties & sauzen</button>}
            <button className={primary} disabled={!menu.categories.length} onClick={() => edit({ kind: 'item' })}>Nieuw item</button>
          </div>
          <div className="overflow-x-auto rounded border border-outline">
            <table className="w-full text-left">
              <thead className="text-xs text-secondary"><tr>{['Item', 'Categorie', 'Prijs', 'Voorraad', 'Toestel', 'Status'].map(h => <th className="p-4" key={h}>{h}</th>)}</tr></thead>
              <tbody className="bg-white">
                {visible.map(i => <tr key={i.id} className="cursor-pointer border-t border-outline hover:bg-gray-50" onClick={() => setSelected(i.id)}>
                  <td className="p-4"><label className="flex items-center gap-2"><input type="radio" name="selected" checked={i === item} onChange={() => setSelected(i.id)} />{i.name}</label></td>
                  <td className="p-4">{menu.categories.find(c => c.id === i.categoryId)?.name}</td>
                  <td className="p-4">{price(i.price)}</td><td className="p-4">{i.currentStock}</td>
                  <td className="p-4">{menu.devices.find(d => d.id === i.deviceId)?.name ?? 'Geen'}</td>
                  <td className="p-4">{!i.isActive ? 'Inactief' : i.isPaused ? 'Gepauzeerd' : i.currentStock ? 'Beschikbaar' : 'Uitverkocht'}</td>
                </tr>)}
              </tbody>
            </table>
          </div>
          {item ? <div className="flex flex-wrap gap-3">
            <button className={primary} onClick={() => edit({ kind: 'item', item })}>Bewerk {item.name}</button>
            {admin && <button className={secondary} onClick={() => edit({ kind: 'stock', path: 'items/' + item.id, value: item })}>Voorraad aanvullen</button>}
            <button className={secondary} onClick={() => save(async () => {
              await api('/api/menu/items/' + item.id + '/pause', 'PUT', { isPaused: !item.isPaused })
              return item.isPaused ? 'Item hervat.' : 'Item gepauzeerd.'
            })}>{item.isPaused ? 'Hervat item' : 'Pauzeer item'}</button>
            <button className={secondary} onClick={() => remove('items/' + item.id, item.name)}>Verwijderen</button>
          </div> : <p>{menu.categories.length ? 'Geen items gevonden.' : 'Maak eerst een categorie aan via Categorieën beheren.'}</p>}
        </> : <>
          {view === 'categories' ? <section className={panel}>
            {menu.categories.map(c => <div key={c.id} className="flex flex-wrap gap-4 border-b border-outline pb-3">
              <button className={link} onClick={() => edit({ kind: 'category', value: c })}>{c.sortOrder} · {c.name}</button>
              {!c.items.length && <button className={link} onClick={() => remove('categories/' + c.id, c.name)}>Verwijderen</button>}
            </div>)}
            <button className={secondary + ' justify-self-start'} onClick={() => edit({ kind: 'category' })}>Categorie toevoegen</button>
          </section> : <div className="grid gap-6 xl:grid-cols-2">
            {item && <section className={panel}>
              <h2 className="text-xl font-bold">Optiegroepen · {item.name}</h2>
              {item.optionGroups.map(g => <div className="grid gap-2 border-b border-outline pb-3" key={g.id}>
                <button className={link} onClick={() => edit({ kind: 'group', item, value: g })}>{g.name} · maximaal {g.maxSelections}</button>
                <p>{g.options.map(o => o.name).join(', ')}</p>
                <button className={link} onClick={() => remove('items/' + item.id + '/option-groups/' + g.id, g.name)}>Groep verwijderen</button>
              </div>)}
              <button className={secondary} disabled={!menu.options.length} onClick={() => edit({ kind: 'group', item })}>Optiegroep toevoegen</button>
            </section>}
            <section className={panel}>
              <h2 className="text-xl font-bold">Beschikbare opties</h2>
              {menu.options.map(o => <div className="flex flex-wrap items-center gap-3 border-b border-outline pb-3" key={o.id}>
                <button className={link} onClick={() => edit({ kind: 'option', value: o })}>{o.name}</button>
                <span>{price(o.surcharge)} · {o.currentStock ?? 'Onbeperkt'}</span>
                {o.currentStock !== null && <button className={link} onClick={() => edit({ kind: 'stock', path: 'options/' + o.id, value: o })}>Aanvullen</button>}
                <button className={link} onClick={() => remove('options/' + o.id, o.name)}>Verwijderen</button>
              </div>)}
              <button className={secondary} onClick={() => edit({ kind: 'option' })}>Optie toevoegen</button>
            </section>
          </div>}
          <button className={secondary + ' justify-self-start'} onClick={() => setView('items')}>Terug naar menu</button>
        </>}
    </fieldset>
  </StaffLayout>
}
