import { Link, Navigate, useParams } from 'react-router-dom'
import { useAuth } from '../../auth/useAuth'
import { usePreferences } from '../../preferences'
import RelationshipDirectory from './RelationshipDirectory'

export default function ProfileFriendsPage() {
  const { userId } = useParams()
  const { session } = useAuth()
  const { t } = usePreferences()
  if (!userId || !session) return <Navigate to="/profile" replace />

  return (
    <div className="mx-auto max-w-[1200px] px-4 py-5 sm:px-6">
      <Link to={`/profile/${userId}`} className="mb-4 inline-flex min-h-9 items-center gap-2 rounded-lg px-2 text-sm font-semibold text-primary hover:bg-surface-2">
        <span aria-hidden="true">←</span> {t('viewProfile')}
      </Link>
      <RelationshipDirectory userId={userId} viewerUserId={session.user.id} />
    </div>
  )
}
