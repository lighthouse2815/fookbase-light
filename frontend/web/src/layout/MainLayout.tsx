import { matchPath, Navigate, Outlet, useLocation } from 'react-router-dom'
import { useAuth } from '../auth/useAuth'
import { adProposalsPath } from '../routes/paths'
import CatClawTransition from '../shared/components/CatClawTransition'
import TopNavbar from './TopNavbar'
import Sidebar from './Sidebar'

export default function MainLayout() {
  const location = useLocation()
  const { session } = useAuth()
  const isFeed = location.pathname === '/feed'

  if (!session) {
    const returnTo = matchPath(adProposalsPath, location.pathname) ? adProposalsPath : undefined
    return <Navigate to="/login" replace state={returnTo ? { returnTo } : undefined} />
  }

  return (
    <div className="flex flex-col min-h-screen bg-bg">
      {matchPath('/feed', location.pathname) && <CatClawTransition />}
      {/* Top Navbar */}
      <TopNavbar key={session.user.id} />

      {/* Body: Sidebar + Main Content */}
      <div className="flex mt-[var(--app-header-height)] min-h-[calc(100dvh-var(--app-header-height))]">
        {isFeed && <Sidebar alignWithCenteredFeed />}

        {/* Main content */}
        <main
          key={location.pathname}
          className="min-h-full min-w-0 flex-1"
          style={{ animation: 'fade-in 0.25s ease' }}
        >
          <Outlet />
        </main>
      </div>
    </div>
  )
}
