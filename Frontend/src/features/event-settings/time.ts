const brussels = new Intl.DateTimeFormat('sv-SE', {
  timeZone: 'Europe/Brussels', dateStyle: 'short', timeStyle: 'medium',
})

export function localTime(instant: string | null) {
  return instant ? brussels.format(new Date(instant)).replace(' ', 'T') : ''
}

export function toInstant(value: string, original: string | null) {
  const local = value.length === 16 ? value + ':00' : value
  if (original && localTime(original) === local) return original
  const matches = ['+01:00', '+02:00'].map(offset => local + offset)
    .filter(instant => localTime(instant) === local)
  return matches.length === 1 ? matches[0] : null
}
