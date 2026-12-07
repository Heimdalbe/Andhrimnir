import heimdalBanner from './assets/heimdal-banner-white.webp'
import TableNumberPage from './features/table-number/TableNumberPage'

function App() {
  return (
    <div className="min-h-dvh bg-white text-ink">
      <header className="border-b-[3px] border-accent bg-inverse">
        <div className="mx-auto flex h-16 max-w-[390px] items-center px-6">
          <img className="h-auto w-36" src={heimdalBanner} alt="Heimdal" width="1392" height="440" />
        </div>
      </header>

      <TableNumberPage />
    </div>
  )
}

export default App
