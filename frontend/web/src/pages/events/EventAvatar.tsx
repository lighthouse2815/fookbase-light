import { useState } from 'react'
import { resolveProfileImageUrl } from '../../api/users'

export default function EventAvatar({ name, avatarUrl }: { name: string; avatarUrl?: string | null }) {
  const [failedAvatarUrl, setFailedAvatarUrl] = useState<string | null>(null)

  return (
    <span className="grid h-8 w-8 shrink-0 place-items-center overflow-hidden rounded-full bg-primary text-[10px] font-bold text-white">
      {avatarUrl && failedAvatarUrl !== avatarUrl
        ? <img src={resolveProfileImageUrl(avatarUrl)} alt="" loading="lazy" decoding="async" onError={() => setFailedAvatarUrl(avatarUrl)} className="h-full w-full object-cover" />
        : name.slice(0, 2).toLocaleUpperCase('vi-VN')}
    </span>
  )
}
