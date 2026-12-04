import { useState } from 'react'
import type { FormEvent } from 'react'
import heimdalBanner from './assets/heimdal-banner-white.png'

const tableParameter = 'tafel'
const buttonStyle = 'min-h-12 cursor-pointer rounded-full px-4 py-3 text-sm/5 font-semibold'

function normalizeTableNumber(value: string) {
  const tableNumber = value.trim().toUpperCase()
  return /^(?:[A-Z]+[0-9]+|0*[1-9][0-9]*)?$/.test(tableNumber) ? tableNumber : null
}

function App() {
  const [tableNumber, setTableNumber] = useState(() =>
    normalizeTableNumber(new URLSearchParams(window.location.search).get(tableParameter) ?? '') ?? '',
  )
  const [draft, setDraft] = useState(tableNumber)
  const [feedback, setFeedback] = useState<{ text: string; error?: boolean }>()

  function saveTableNumber(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    const next = normalizeTableNumber(draft)
    if (next === null) {
      setFeedback({ text: 'Vul een geldig tafelnummer in, bijvoorbeeld 12 of A12.', error: true })
      return
    }

    const url = new URL(window.location.href)
    if (next) {
      url.searchParams.set(tableParameter, next)
    } else {
      url.searchParams.delete(tableParameter)
    }
    window.history.replaceState(window.history.state, '', url)
    setTableNumber(next)
    setDraft(next)
    setFeedback({ text: next ? 'Tafelnummer bewaard.' : 'Tafelnummer verwijderd.' })
  }

  function resetTableNumber(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    setDraft(tableNumber)
    setFeedback(undefined)
  }

  return (
    <div className="min-h-dvh bg-white text-ink">
      <header className="border-b-[3px] border-accent bg-inverse">
        <div className="mx-auto flex h-16 max-w-[390px] items-center px-6">
          <img className="h-auto w-36" src={heimdalBanner} alt="Heimdal" width="1392" height="440" />
        </div>
      </header>

      <main className="mx-auto max-w-[390px] px-6 py-5">
        <h1 className="text-2xl/[30px] font-extrabold">Tafelnummer wijzigen</h1>
        <p id="table-description" className="mt-2 text-sm/[21px] text-secondary">
          De crew gebruikt je tafelnummer om je terug te vinden. Je haalt zelf af aan de balie.
        </p>

        <form className="mt-4 grid gap-4" onSubmit={saveTableNumber} onReset={resetTableNumber}>
          <div className="grid gap-2">
            <label htmlFor="table-number" className="text-sm/5 font-semibold">Tafelnummer</label>
            <input
              id="table-number"
              name={tableParameter}
              autoCapitalize="characters"
              autoComplete="off"
              spellCheck={false}
              className="h-12 w-full rounded-sm border border-field px-4 text-sm/[21px] focus-visible:outline-2 focus-visible:outline-primary"
              value={draft}
              aria-invalid={feedback?.error}
              aria-describedby={feedback?.error ? 'table-description table-feedback' : 'table-description'}
              onChange={(event) => {
                setDraft(event.target.value)
                setFeedback(undefined)
              }}
            />
            {feedback?.error && (
              <p id="table-feedback" className="text-[13px]/5 text-danger" role="alert">{feedback.text}</p>
            )}
          </div>
          <button type="submit" className={`${buttonStyle} bg-primary text-white`}>Tafelnummer bewaren</button>
          <button type="reset" className={`${buttonStyle} border border-outline text-primary`}>Annuleren</button>
          {feedback && !feedback.error && <p className="text-sm/5 text-primary" role="status">{feedback.text}</p>}
        </form>
      </main>
    </div>
  )
}

export default App
