import { useEffect, useRef, useState, type SubmitEvent } from 'react'
import { api } from '../../api'
import StaffLayout from '../staff/StaffLayout'

type DeviceInput = { name: string; count: number; placesPerDevice: number; isActive: boolean }
export type Device = DeviceInput & { id: number }

const endpoint = '/api/devices'
const blank: DeviceInput = { name: '', count: 1, placesPerDevice: 1, isActive: true }
const button = 'min-h-12 cursor-pointer rounded-full px-4 font-semibold disabled:opacity-60'
const secondary = button + ' border border-outline bg-white text-primary hover:bg-gray-50'
const input = 'mt-2 block h-12 w-full rounded border border-field px-3 font-normal'

export default function DevicesPage() {
  const [devices, setDevices] = useState<Device[]>()
  const [selected, setSelected] = useState<Device | null>(null)
  const [busy, setBusy] = useState(false)
  const [loadError, setLoadError] = useState(false)
  const [saveError, setSaveError] = useState('')
  const [message, setMessage] = useState('')
  const dialog = useRef<HTMLDialogElement>(null)
  const form = useRef<HTMLFormElement>(null)

  useEffect(() => {
    let active = true
    api<Device[]>(endpoint).then(result => {
      if (active) setDevices(result)
    }).catch(() => {
      if (active) setLoadError(true)
    })
    return () => { active = false }
  }, [])

  function edit(device: Device | null) {
    setSelected(device)
    setSaveError('')
    setMessage('')
    form.current?.reset()
    dialog.current?.showModal()
  }

  async function save(event: SubmitEvent<HTMLFormElement>) {
    event.preventDefault()
    if (busy) return
    const fields = new FormData(event.currentTarget)
    const name = String(fields.get('name')).trim()
    if (!name) return setSaveError('Geef het toestel een naam.')
    const change: DeviceInput = {
      name,
      count: Number(fields.get('count')),
      placesPerDevice: Number(fields.get('placesPerDevice')),
      isActive: fields.has('isActive'),
    }
    setBusy(true)
    setSaveError('')
    try {
      if (selected) {
        await api(endpoint + '/' + selected.id, 'PUT', change)
        setDevices(current => current?.map(device => device.id === selected.id ? { ...device, ...change } : device))
      } else {
        const created = await api<Device>(endpoint, 'POST', change)
        setDevices(current => [...(current ?? []), created])
      }
      setMessage('Toestel opgeslagen.')
      dialog.current?.close()
    } catch {
      setSaveError('Opslaan mislukt. Controleer de gegevens en probeer opnieuw.')
    } finally {
      setBusy(false)
    }
  }

  const values = selected ?? blank

  return (
    <StaffLayout title="Capaciteit & tijdsloten">
      <div className="p-4 md:px-8 md:py-6">
        <section className="grid gap-4 border-t border-outline bg-white p-4" aria-labelledby="devices-title">
          <h2 id="devices-title" className="text-xl font-bold">Toestellen</h2>
          {loadError && <p role="alert" className="text-danger">Toestellen laden mislukt. Vernieuw de pagina.</p>}
          {!devices && !loadError && <p role="status">Toestellen laden…</p>}
          {devices && <>
            <div className="overflow-x-auto rounded border border-outline">
              <table className="w-full text-left">
                <thead className="bg-[#f4f5f2] text-xs font-semibold">
                  <tr>{['Type', 'Actief', 'Plaatsen per toestel', 'Actie'].map(label => <th key={label} scope="col" className="p-3">{label}</th>)}</tr>
                </thead>
                <tbody>
                  {devices.length === 0 && <tr><td colSpan={4} className="p-3">Nog geen toestellen.</td></tr>}
                  {devices.map(device => <tr key={device.id} className="border-t border-outline">
                    <th scope="row" className="p-3 font-medium">{device.name}</th>
                    <td className="p-3">{device.isActive ? device.count : 'Uitgeschakeld'}</td>
                    <td className="p-3">{device.placesPerDevice}</td>
                    <td className="p-3"><button className="min-h-11 cursor-pointer font-semibold text-primary hover:underline" onClick={() => edit(device)} aria-label={device.name + ' aanpassen'}>Aanpassen</button></td>
                  </tr>)}
                </tbody>
              </table>
            </div>
            <button type="button" className={secondary + ' justify-self-start'} onClick={() => edit(null)}>Toestel toevoegen</button>
          </>}
          <p className="text-secondary">Wijzigingen gelden voor nieuwe tijdsloten. Bevestigde bestellingen blijven behouden.</p>
        </section>
        {message && <p className="mt-4 text-primary" role="status">{message}</p>}
      </div>
      <dialog ref={dialog} aria-labelledby="device-title" onCancel={event => { if (busy) event.preventDefault() }}
        className="m-auto w-[min(540px,92vw)] max-h-[90dvh] overflow-y-auto p-6 text-ink backdrop:bg-black/50">
        <h2 id="device-title" className="text-xl font-bold">{selected ? 'Toestel aanpassen' : 'Toestel toevoegen'}</h2>
        <form ref={form} onSubmit={save} key={selected?.id ?? 'new'}>
          <fieldset disabled={busy} className="mt-4 grid gap-4">
            <label className="font-semibold">Naam
              <input name="name" className={input} defaultValue={values.name} maxLength={255} required />
            </label>
            <label className="font-semibold">Aantal toestellen
              <input name="count" className={input} type="number" defaultValue={values.count} min="0" max="2147483647" required />
            </label>
            <label className="font-semibold">Plaatsen per toestel
              <input name="placesPerDevice" className={input} type="number" defaultValue={values.placesPerDevice} min="1" max="2147483647" required />
            </label>
            <label className="flex gap-2 font-semibold"><input name="isActive" type="checkbox" defaultChecked={values.isActive} /> Actief</label>
            {saveError && <p role="alert" className="text-danger">{saveError}</p>}
            <div className="flex flex-wrap gap-3">
              <button type="button" className={secondary} onClick={() => dialog.current?.close()}>Terug</button>
              <button className={button + ' bg-primary text-white hover:brightness-90'}>Opslaan</button>
            </div>
          </fieldset>
        </form>
      </dialog>
    </StaffLayout>
  )
}
