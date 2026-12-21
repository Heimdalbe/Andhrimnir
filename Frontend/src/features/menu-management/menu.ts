import { api, ApiError } from '../../api'
import type { Device } from '../devices/DevicesPage'

export type Named = { id: number; name: string }
export type Option = Named & { surcharge: number; currentStock: number | null }
export type Group = Named & { maxSelections: number; options: Option[] }
export type Item = Named & {
  categoryId: number
  description: string | null
  price: number
  initialStock: number
  currentStock: number
  isActive: boolean
  isPaused: boolean
  deviceId: number | null
  preparationMinutes: number | null
  placesRequired: number | null
  allergens: string[]
  photoUrl: string | null
  optionGroups: Group[]
}
export type Category = Named & { sortOrder: number; items: Item[] }

export async function loadMenu(admin: boolean) {
  const [categories, devices, allergens, options] = await Promise.all([
    api<Category[]>('/api/menu'), api<Device[]>('/api/devices'),
    api<string[]>('/api/menu/allergens'), admin ? api<Option[]>('/api/menu/options') : [],
  ])
  return { categories, devices, allergens, options }
}

export type Menu = Awaited<ReturnType<typeof loadMenu>>

export function failure(error: unknown) {
  if (error instanceof ApiError) {
    if (typeof error.body === 'string') return error.body
    const details = error.body as { errors?: Record<string, string[]> } | null
    if (details?.errors) return Object.values(details.errors).flat().join(' ')
    if (error.status === 403) return 'Je hebt geen toegang tot deze actie.'
  }
  return 'Wijziging niet bevestigd. Controleer de gegevens en vernieuw de pagina.'
}

export const price = (amount: number) => 'HMDL ' + amount.toFixed(2).replace('.', ',')
export const panel = 'grid min-w-0 content-start gap-4 border-t border-outline bg-white p-4'
export const field = 'mt-2 block h-12 w-full min-w-0 rounded border border-field bg-white px-3 font-normal'
export const button = 'min-h-12 cursor-pointer rounded-full px-4 font-semibold disabled:cursor-default disabled:opacity-50'
export const primary = button + ' bg-primary text-white hover:brightness-90'
export const secondary = button + ' border border-outline bg-white text-primary hover:bg-gray-50'
