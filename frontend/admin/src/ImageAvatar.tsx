import { useState } from 'react'
import { apiBaseUrl } from './api/client'

export function ImageAvatar({ name, avatarUrl }: { name: string; avatarUrl: string | null }) {
  const [failedUrl, setFailedUrl] = useState<string | null>(null)
  const src = avatarUrl?.startsWith('/') ? `${apiBaseUrl}${avatarUrl}` : avatarUrl

  return <span className="avatar image-avatar" aria-hidden="true">
    {src && src !== failedUrl ? <img src={src} alt="" width={44} height={44} loading="lazy" decoding="async"
      className="size-full object-cover" onError={() => setFailedUrl(src)} /> : name.trim().charAt(0) || '?'}
  </span>
}
