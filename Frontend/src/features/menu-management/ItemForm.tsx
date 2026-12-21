import { useState, type SubmitEvent } from 'react'
import { api } from '../../api'
import { field, panel, primary, secondary, type Item, type Menu } from './menu'
import upload from './upload.svg'

type Props = {
  menu: Menu
  item?: Item
  categoryId: number
  selectItem: (id: number) => void
  cancel: () => void
  save: (operation: () => Promise<string>) => void
}

export default function ItemForm({ menu, item, categoryId, selectItem, cancel, save }: Props) {
  const [deviceId, setDeviceId] = useState(item?.deviceId)
  const device = menu.devices.find(d => d.id === deviceId)

  function submit(e: SubmitEvent<HTMLFormElement>) {
    e.preventDefault()
    const data = new FormData(e.currentTarget)
    const photo = data.get('photo') as File
    const body = {
      name: data.get('name'), description: data.get('description'),
      categoryId: Number(data.get('category')), price: Number(data.get('price')),
      initialStock: item?.initialStock ?? Number(data.get('stock')),
      isActive: data.has('active'), allergens: data.getAll('allergen'),
      deviceId: device?.id ?? null,
      preparationMinutes: device ? Number(data.get('minutes')) : null,
      placesRequired: device ? Number(data.get('places')) : null,
    }
    save(async () => {
      const path = '/api/menu/items'
      const id = item ? item.id : (await api<Item>(path, 'POST', body)).id
      if (item) await api(path + '/' + id, 'PUT', body)
      selectItem(id)
      try {
        const url = path + '/' + id + '/photo'
        if (photo.name) await api(url, 'PUT', photo)
        else if (data.has('remove')) await api(url, 'DELETE')
      } catch {
        return 'Item opgeslagen. De foto kon niet worden verwerkt. Bewerk het item om opnieuw te proberen.'
      }
      return 'Item opgeslagen.'
    })
  }

  return <form className="grid gap-6 lg:grid-cols-2" onSubmit={submit}>
    <div className={panel + ' font-semibold'}>
      <label>Naam<input className={field} name="name" required maxLength={255} defaultValue={item?.name} /></label>
      <label>Beschrijving<input className={field} name="description" maxLength={255} defaultValue={item?.description ?? ''} /></label>
      <div className="grid grid-cols-2 gap-3">
        <label>Prijs in HMDL<input className={field} name="price" type="number" min="0" max="99999999.99" step="0.01" required defaultValue={item?.price} /></label>
        <label>Categorie<select className={field} name="category" required defaultValue={item?.categoryId ?? (categoryId || undefined)}>
          {menu.categories.map(c => <option key={c.id} value={c.id}>{c.name}</option>)}
        </select></label>
      </div>
      <div className="grid gap-3 sm:grid-cols-3">
        <label>Toestel<select className={field} value={deviceId ?? ''} onChange={e => setDeviceId(Number(e.target.value) || null)}>
          <option value="">Geen</option>
          {menu.devices.map(d => <option key={d.id} value={d.id}>{d.name}{d.isActive && d.count ? '' : ' (uit)'}</option>)}
        </select></label>
        {device && <>
          <label>Plaatsen<input className={field} type="number" name="places" min="1" max={device.placesPerDevice} required defaultValue={item?.placesRequired ?? 1} /></label>
          <label>Bereiding (min)<input className={field} name="minutes" type="number" required min="1" max="50339" defaultValue={item?.preparationMinutes ?? ''} /></label>
        </>}
      </div>
      <div className="grid grid-cols-2 gap-3">
        <label>{item ? 'Voorraad' : 'Beginvoorraad'}<input className={field} name="stock" type="number" min="0" required readOnly={!!item} defaultValue={item?.currentStock ?? 0} /></label>
        <label className="self-center"><input type="checkbox" name="active" defaultChecked={item?.isActive ?? true} /> Actief</label>
      </div>
      {item?.photoUrl && <label><img className="mb-2 h-24 rounded" src={item.photoUrl} alt={item.name} /><input type="checkbox" name="remove" /> Foto verwijderen</label>}
      <label className="grid cursor-pointer gap-2 rounded border border-outline p-3 text-primary">
        <img className="mx-auto" src={upload} alt="" />Productfoto (max. 5 MB)
        <input type="file" name="photo" className="w-full font-normal" accept="image/png,image/jpeg,image/webp" onChange={e => e.target.setCustomValidity((e.target.files?.[0]?.size ?? 0) > 5242880 ? 'Kies een foto van maximaal 5 MB.' : '')} />
      </label>
    </div>
    <div className="grid content-start gap-6">
      <section className={panel}>
        <h2 className="text-xl font-bold">Allergenen</h2>
        <div className="grid grid-cols-2 gap-3">{menu.allergens.map(a =>
          <label key={a}><input type="checkbox" name="allergen" className="mr-2" value={a} defaultChecked={item?.allergens.includes(a)} />{a}</label>)}</div>
      </section>
      {!!item?.optionGroups.length && <section className={panel}>
        <h2 className="text-xl font-bold">Optiegroepen</h2>
        {item.optionGroups.map(g => <p key={g.id}>{g.name} · maximaal {g.maxSelections}</p>)}
      </section>}
    </div>
    <div className="flex flex-wrap gap-3 lg:col-span-2">
      <button type="button" className={secondary} onClick={cancel}>Annuleren</button>
      <button className={primary}>Wijzigingen opslaan</button>
    </div>
  </form>
}
