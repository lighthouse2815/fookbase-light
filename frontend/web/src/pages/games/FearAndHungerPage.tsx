import { Link } from 'react-router-dom'
import './games.css'

const gameUrl = 'https://fear-and-hunger-web.pages.dev/'

export default function FearAndHungerPage() {
  return (
    <section className="games-page" aria-labelledby="fear-and-hunger-title">
      <div className="games-page__inner">
        <Link to="/games" className="games-back-button no-underline">
          <span aria-hidden="true">←</span> Tất cả trò chơi
        </Link>
        <div className="mb-4 flex flex-wrap items-center justify-between gap-3">
          <h1 id="fear-and-hunger-title" className="font-heading text-2xl font-bold text-text sm:text-3xl">
            Fear &amp; Hunger
          </h1>
          <a href={gameUrl} target="_blank" rel="noopener noreferrer" className="text-sm font-semibold text-primary-light hover:underline">
            Mở ở tab mới <span aria-hidden="true">↗</span>
          </a>
        </div>
        <iframe
          allowFullScreen
          className="block h-[75dvh] min-h-80 w-full rounded-2xl border border-border bg-black"
          referrerPolicy="no-referrer"
          sandbox="allow-forms allow-same-origin allow-scripts"
          src={gameUrl}
          title="Fear & Hunger"
        />
      </div>
    </section>
  )
}
