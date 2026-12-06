import { useMemo, useState } from 'react'
import { useMutation } from '@tanstack/react-query'
import { eventsApi, type Event } from '../../api/events'
import type { UserProfileSummary } from '../../api/search'
import { useAuth } from '../../auth/useAuth'
import AppDialog from '../../shared/components/AppDialog'
import UserSearchPicker from '../../shared/components/UserSearchPicker'
import { showToast } from '../../shared/toastState'
import EventAvatar from './EventAvatar'

export default function EventInviteDialog({ event, onClose }: { event: Event; onClose: () => void }) {
  const { session } = useAuth()
  const [selected, setSelected] = useState<UserProfileSummary | null>(null)
  const [sent, setSent] = useState<UserProfileSummary[]>([])
  const excluded = useMemo(() => [session!.user.id, ...sent.map((user) => user.userId)], [session, sent])
  const invite = useMutation({
    mutationFn: (user: UserProfileSummary) => eventsApi.invite(event.id, user.userId),
    onSuccess: (_, user) => {
      setSent((current) => [...current, user])
      setSelected(null)
      showToast(`Đã gửi lời mời đến ${user.displayName}.`, 'success')
    },
  })

  return <AppDialog title="Mời tham gia sự kiện" closeLabel="Đóng" closeDisabled={invite.isPending} onClose={() => { if (!invite.isPending) onClose() }}>
    <p className="mt-2 text-sm text-text-muted">Mời mọi người cùng tham gia <strong className="text-text">{event.name}</strong>.</p>
    <form className="mt-5" onSubmit={(submit) => { submit.preventDefault(); if (selected && !invite.isPending) invite.mutate(selected) }}>
      <fieldset disabled={invite.isPending} className="min-w-0 border-0 p-0">
        <p className="mb-2 text-sm font-semibold text-text">Tìm người muốn mời</p>
        <UserSearchPicker label="Tìm người muốn mời" excludedUserIds={excluded} onSelect={(user) => { setSelected(user); invite.reset() }} />
        {selected && <div className="mt-3 flex items-center gap-3 rounded-xl border border-primary/30 bg-primary/10 p-3"><EventAvatar name={selected.displayName} avatarUrl={selected.avatarUrl} /><span className="min-w-0 flex-1 truncate text-sm font-semibold text-text">{selected.displayName}</span><button type="button" aria-label="Bỏ người đã chọn" className="rounded px-2 text-lg text-text-muted hover:bg-surface-2" onClick={() => setSelected(null)}>×</button></div>}
      </fieldset>
      {invite.isError && <p role="alert" className="mt-3 text-sm text-danger">{invite.error instanceof Error ? invite.error.message : 'Không thể gửi lời mời. Vui lòng thử lại.'}</p>}
      {sent.length > 0 && <div className="mt-5"><p className="text-xs font-semibold text-text-muted">Đã gửi lời mời ({sent.length})</p><ul className="mt-2 max-h-36 space-y-2 overflow-y-auto">{sent.map((user) => <li key={user.userId} className="flex items-center gap-2 text-sm text-text"><EventAvatar name={user.displayName} avatarUrl={user.avatarUrl} /><span className="min-w-0 truncate">{user.displayName}</span><span className="ml-auto text-xs text-primary">Đã mời</span></li>)}</ul></div>}
      <div className="mt-6 flex justify-end gap-2"><button type="button" className="event-button" disabled={invite.isPending} onClick={onClose}>Đóng</button><button type="submit" className="event-button event-button-primary" disabled={!selected || invite.isPending}>{invite.isPending ? 'Đang gửi…' : 'Gửi lời mời'}</button></div>
    </form>
  </AppDialog>
}
