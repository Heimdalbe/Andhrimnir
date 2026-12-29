import assert from 'node:assert/strict'
import test from 'node:test'
import { overdue, preparationTotals, preparationActions } from '../src/features/kitchen/board.ts'

test('alleen open tickets voorbij het afhaalmoment zijn te laat', () => {
  const pickupAt = '2027-01-01T00:00:00Z'
  const now = Date.parse(pickupAt) + 1
  for (const status of ['Nieuw', 'Bezig', 'Klaar', 'Afgehaald']) {
    assert.equal(overdue({ status, pickupAt }, now), ['Nieuw', 'Bezig'].includes(status))
    assert.equal(overdue({ status, pickupAt }, now - 1), false)
    assert.equal(overdue({ status, pickupAt: null }, now), false)
  }
})

test('bereidingstijd telt aantallen over alle delen van dezelfde bestelling', () => {
  const totals = preparationTotals([
    { orderId: 1, quantity: 2, preparationMinutes: 5 },
    { orderId: 2, quantity: 1, preparationMinutes: null },
    { orderId: 1, quantity: 1, preparationMinutes: 3 },
  ])
  assert.deepEqual([...totals], [[1, 13], [2, 0]])
})

test('keuken kan alleen de volgende of vorige bereidingsstap kiezen', () => {
  const actions = (status, slotStart = '2027-01-01T00:00:00Z', requestId = null) =>
    preparationActions({ status, slotStart, requestId }).map(action => action.next)
  assert.deepEqual(actions('Nieuw'), ['Bezig'])
  assert.deepEqual(actions('Bezig'), ['Klaar', 'Nieuw'])
  assert.deepEqual(actions('Klaar'), ['Bezig'])
  assert.deepEqual(actions('Klaar', null), [])
  assert.deepEqual(actions('Afgehaald'), [])
  assert.deepEqual(actions('Nieuw', undefined, 7), [])
})
