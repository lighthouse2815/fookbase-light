import { useEffect, useId, useRef, useState } from 'react'
import { X } from 'lucide-react'
import { AccountAvatar } from './AccountAvatar'
import { ModerationHistory } from './ModerationHistory'
import { adminApi, type AdminUser, type AdminUserProfile, type UserModerationState } from './api/admin'
import { ApiError } from './api/client'
import { usePreferences } from './preferences'

type ProfileResult =
  | { status: 'loading' | 'missing' | 'error' }
  | { status: 'ready'; profile: AdminUserProfile }

function DetailFields({ fields }: { fields: Array<{ label: string; value: string | null }> }) {
  return <dl className="grid gap-x-6 gap-y-3 sm:grid-cols-2">
    {fields.map(({ label, value }) => <div key={label} className="min-w-0">
      <dt className="text-xs font-medium text-text-muted">{label}</dt>
      <dd className="mt-0.5 text-sm font-semibold [overflow-wrap:anywhere]">{value || '—'}</dd>
    </div>)}
  </dl>
}

export default function UserDetailDialog({ user, moderationState, currentTime, onClose }: {
  user: AdminUser
  moderationState?: UserModerationState
  currentTime: number
  onClose: () => void
}) {
  const { language, t } = usePreferences()
  const titleId = useId()
  const dialog = useRef<HTMLDialogElement>(null)
  const [profileResult, setProfileResult] = useState<ProfileResult>({ status: 'loading' })
  const [attempt, setAttempt] = useState(0)

  useEffect(() => { dialog.current?.showModal() }, [])

  useEffect(() => {
    const request = new AbortController()
    void adminApi.getUserProfile(user.id, request.signal).then((profile) => {
      if (!request.signal.aborted) setProfileResult({ status: 'ready', profile })
    }).catch((error: unknown) => {
      if (request.signal.aborted) return
      setProfileResult({ status: error instanceof ApiError && error.status === 404 ? 'missing' : 'error' })
    })
    return () => request.abort()
  }, [user.id, attempt])

  const format = new Intl.DateTimeFormat(language, { dateStyle: 'medium', timeStyle: 'short' })
  const profile = profileResult.status === 'ready' ? profileResult.profile : null
  const disabledAt = moderationState ? moderationState.disabledAtUtc : user.moderationDisabledAtUtc
  const suspension = moderationState ? moderationState.suspendedUntilUtc : user.suspendedUntilUtc
  const suspendedUntil = suspension && Date.parse(suspension) > currentTime ? suspension : null
  const status = disabledAt ? t('moderationDisabled') : !user.isActive ? t('disabled')
    : suspendedUntil ? t('suspendedAccount') : t('active')
  const warningCount = moderationState?.warningCount ?? user.warningCount ?? 0
  const accountFields = [
    { label: t('accountId'), value: user.id },
    { label: t('email'), value: user.email },
    { label: t('accountRoles'), value: user.roles.join(', ') },
    { label: t('joined'), value: format.format(new Date(user.createdAt)) },
    { label: t('accountStatus'), value: status },
    { label: t('warningCount'), value: warningCount.toLocaleString(language) },
  ]
  if (suspendedUntil) accountFields.push({ label: t('suspendedUntil'), value: format.format(new Date(suspendedUntil)) })
  if (disabledAt) accountFields.push({ label: t('disabledAt'), value: format.format(new Date(disabledAt)) })

  return (
    <dialog ref={dialog} aria-labelledby={titleId} onClose={onClose}
      className="m-auto max-h-[88dvh] w-11/12 max-w-2xl overflow-y-auto rounded-xl border border-border bg-surface p-0 text-text backdrop:bg-black/60">
      <header className="sticky top-0 z-10 flex items-center justify-between gap-3 border-b border-border bg-surface px-4 py-3 sm:px-5">
        <h2 id={titleId} className="font-heading text-lg font-bold">{t('accountDetails')}</h2>
        <button type="button" aria-label={t('close')} className="icon-button shrink-0" onClick={() => dialog.current?.close()}><X size={18} /></button>
      </header>
      <div className="grid gap-5 p-4 sm:p-5">
        <div className="flex min-w-0 items-center gap-3">
          <AccountAvatar user={{ id: user.id, username: user.username, avatarUrl: profile ? profile.avatarUrl : user.avatarUrl }} />
          <div className="min-w-0 [overflow-wrap:anywhere]">
            {profile?.displayName && <p className="text-base font-bold">{profile.displayName}</p>}
            <p className={profile?.displayName ? 'text-sm text-text-muted' : 'text-base font-bold'}>@{user.username}</p>
          </div>
        </div>
        <DetailFields fields={accountFields} />
        <section className="grid gap-2 border-t border-border pt-4">
          <h3 className="font-heading text-sm font-bold">{t('profileDetails')}</h3>
          {profileResult.status === 'loading' && <p role="status" className="text-sm text-text-muted">{t('loadingProfileDetails')}</p>}
          {profileResult.status === 'missing' && <p className="text-sm text-text-muted">{t('unavailableProfile')}</p>}
          {profileResult.status === 'error' && <p role="alert" className="text-sm text-danger">
            {t('unableLoadProfile')} <button type="button" className="underline" onClick={() => {
              setProfileResult({ status: 'loading' })
              setAttempt((current) => current + 1)
            }}>{t('retry')}</button>
          </p>}
          {profile && <>
            {profile.bio && <p className="whitespace-pre-wrap text-sm text-text-muted [overflow-wrap:anywhere]">{profile.bio}</p>}
            <DetailFields fields={[
              { label: t('currentCity'), value: profile.currentCity },
              { label: t('hometown'), value: profile.hometown },
              { label: t('workplace'), value: profile.workplace },
              { label: t('education'), value: profile.education },
              { label: t('profileWebsite'), value: profile.website },
            ]} />
          </>}
        </section>
        <section className="grid gap-2 border-t border-border pt-4">
          <h3 className="font-heading text-sm font-bold">{t('history')}</h3>
          <ModerationHistory kind="user" id={user.id} />
        </section>
      </div>
    </dialog>
  )
}
