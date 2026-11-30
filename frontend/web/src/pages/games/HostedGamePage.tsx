import { Link } from 'react-router-dom'
import './games.css'

export default function HostedGamePage({ title, url }: { title: string; url: string }) {
  return (
    <section className="games-page" aria-labelledby="hosted-game-title">
      <div className="games-page__inner">
        <Link to="/games" className="games-back-button no-underline">
          <span aria-hidden="true">←</span> Tất cả trò chơi
        </Link>
        <div className="mb-4 flex flex-wrap items-center justify-between gap-3">
          <h1 id="hosted-game-title" className="font-heading text-2xl font-bold text-text sm:text-3xl">
            {title}
          </h1>
          <a href={url} target="_blank" rel="noopener noreferrer" className="text-sm font-semibold text-primary-light hover:underline">
            Mở ở tab mới <span aria-hidden="true">↗</span>
          </a>
        </div>
        <iframe
          allowFullScreen
          className="block h-[75dvh] min-h-80 w-full rounded-2xl border border-border bg-black"
          referrerPolicy="no-referrer"
          sandbox="allow-forms allow-same-origin allow-scripts"
          src={url}
          title={title}
        />
      </div>
    </section>
  )
}
