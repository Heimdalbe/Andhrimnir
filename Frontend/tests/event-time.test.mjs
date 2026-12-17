import assert from 'node:assert/strict'
import test from 'node:test'
import { localTime, toInstant } from '../src/features/event-settings/time.ts'

test('Belgische winter- en zomertijd, ook over middernacht', () => {
  assert.equal(localTime(null), '')
  assert.equal(localTime('2027-07-10T23:30:00Z'), '2027-07-11T01:30:00')
  assert.equal(toInstant('2027-07-11T01:30', null), '2027-07-11T01:30:00+02:00')
  assert.equal(toInstant('2027-01-11T01:30', null), '2027-01-11T01:30:00+01:00')
})

test('weiger ontbrekende en dubbele uren, behoud eerder opgeslagen tijdstippen', () => {
  assert.equal(toInstant('2027-03-28T02:30', null), null)
  assert.equal(toInstant('2027-10-31T02:30', null), null)
  const original = '2027-10-31T01:30:00Z'
  assert.equal(toInstant('2027-10-31T02:30', original), original)
})
