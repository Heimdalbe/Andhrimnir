export type OptionChoice = { groupId: number; optionId: number }
export type MenuOption = { id: number; name: string; surcharge: number; isSoldOut: boolean; currentStock: number | null }
export type MenuItem = {
  id: number; name: string; description: string | null; price: number; deviceId: number | null
  photoUrl: string | null; allergens: string[]; isPaused: boolean; isSoldOut: boolean; currentStock: number
  optionGroups: { id: number; name: string; maxSelections: number; options: MenuOption[] }[]
}
export type Category = { id: number; name: string; items: MenuItem[] }

const formatter = new Intl.NumberFormat('nl-BE', { minimumFractionDigits: 2, maximumFractionDigits: 2 })

export const coins = (cents: number) => `HMDL ${formatter.format(cents / 100)}`
export const cents = (amount: number) => Math.round(amount * 100)
