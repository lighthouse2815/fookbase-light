import { useState } from 'react'
import type { AdminUser } from './api/admin'
import { apiBaseUrl } from './api/client'

export function AccountAvatar({ user }: { user: Pick<AdminUser, 'id' | 'avatarUrl' | 'username'> }) {
  const [failedUrl, setFailedUrl] = useState<string | null>(null)
  // Older admin responses omit avatarUrl, but still serve profile avatars.
  const avatarPath = user.avatarUrl === undefined
    ? `/api/users/${encodeURIComponent(user.id)}/avatar`
    : user.avatarUrl
  const src = avatarPath?.startsWith('/') ? `${apiBaseUrl}${avatarPath}` : avatarPath

  return <span className="avatar account-avatar" aria-hidden="true">
    {src && src !== failedUrl ? <img src={src} alt="" width={44} height={44} loading="lazy" decoding="async"
      className="size-full object-cover" onError={() => setFailedUrl(src)} /> : user.username.trim().charAt(0) || '?'}
  </span>
}
