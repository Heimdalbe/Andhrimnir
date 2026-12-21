const format = new Intl.DateTimeFormat('nl-BE', { hour: '2-digit', minute: '2-digit', timeZone: 'Europe/Brussels' })
export const time = (value: string) => format.format(new Date(value))
