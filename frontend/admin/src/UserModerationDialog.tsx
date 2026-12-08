import { Ban, Clock3, LockKeyholeOpen, ShieldAlert, ShieldCheck } from 'lucide-react'
import AdminConfirmDialog from './AdminConfirmDialog'
import { ImageAvatar } from './ImageAvatar'
import SuspensionDurationField from './SuspensionDurationField'
import type { AdminUser } from './api/admin'
import { usePreferences } from './preferences'

const actionIcons = {
  warn: ShieldAlert,
  suspend: Clock3,
  unsuspend: LockKeyholeOpen,
  disable: Ban,
  enable: ShieldCheck,
}

export type UserModerationAction = keyof typeof actionIcons

interface Props {
  user: AdminUser
  action: UserModerationAction
  saving: boolean
  error: string | null
  onClose: () => void
  onConfirm: (durationHours: number) => void
}

export default function UserModerationDialog({ user, action, onConfirm, ...props }: Props) {
  const { t } = usePreferences()
  const tone = action === 'disable' ? 'danger'
    : action === 'suspend' || action === 'warn' ? 'warning' : 'success'

  return <AdminConfirmDialog {...props} title={t(action)} description={t(`${action}AccountDescription`)}
    icon={actionIcons[action]} tone={tone}
    onConfirm={(fields) => onConfirm(Number(fields.get('durationHours')))}
    target={<div className="flex items-center gap-3">
      <ImageAvatar name={user.username} avatarUrl={user.avatarUrl} />
      <div className="min-w-0">
        <p className="text-sm font-bold">@{user.username}</p>
        {user.email && <p className="text-xs text-text-muted">{user.email}</p>}
      </div>
    </div>}>
    {action === 'suspend' && <SuspensionDurationField />}
  </AdminConfirmDialog>
}
