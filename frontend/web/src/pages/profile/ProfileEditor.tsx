import { useId, useState, type FormEvent } from 'react'
import { useQuery } from '@tanstack/react-query'
import { ApiError } from '../../api/client'
import { maximumDisplayNameLength, resolveProfileImageUrl, usersApi, type CurrentUserProfile } from '../../api/users'
import { usePreferences } from '../../preferences'
import AppDialog from '../../shared/components/AppDialog'
import { fallbackVietnamProvinces, getVietnamProvinces } from './vietnamProvinces'

export type ProfileEditorView = 'overview' | 'details' | 'bio'
type ProfilePhotoKind = 'avatar' | 'cover'

interface ProfileEditorProps {
  profile: CurrentUserProfile
  initials: string
  initialView: ProfileEditorView
  uploading: { kind: ProfilePhotoKind; progress: number } | null
  photoError: string | null
  onChoosePhoto: (kind: ProfilePhotoKind) => void
  onProfileUpdated: (profile: CurrentUserProfile) => void
  onClose: () => void
}

const fieldClass = 'w-full rounded-lg border border-border bg-surface-2 px-3 py-2 text-text focus-visible:outline-2 focus-visible:outline-primary'
const secondaryButtonClass = 'rounded-lg border border-border bg-surface-2 px-3 py-2 text-sm font-semibold text-text hover:bg-surface-hover disabled:opacity-50'
const editorTitles = { overview: 'editProfile', details: 'editIntro', bio: 'editBio' } as const

export default function ProfileEditor({ profile, initials, initialView, uploading, photoError, onChoosePhoto, onProfileUpdated, onClose }: ProfileEditorProps) {
  const { language, t } = usePreferences()
  const cityListId = useId()
  const [view, setView] = useState(initialView)
  const [saving, setSaving] = useState(false)
  const [saveError, setSaveError] = useState<string | null>(null)
  const { data: provinceOptions = fallbackVietnamProvinces } = useQuery({
    queryKey: ['vietnam-provinces'],
    queryFn: ({ signal }) => getVietnamProvinces(signal),
    enabled: view === 'details',
    staleTime: 60 * 60 * 1000,
    gcTime: 60 * 60 * 1000,
  })
  const busy = saving || uploading !== null
  const showOverview = view === 'overview'
  const editingBio = view === 'bio'

  const leaveForm = () => {
    if (initialView === 'overview') setView('overview')
    else onClose()
  }

  const saveProfile = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault()
    if (busy) return

    const fields = new FormData(event.currentTarget)
    const bio = String(fields.get('bio') ?? '')
    setSaveError(null)
    setSaving(true)
    try {
      const updated = await usersApi.updateCurrent(editingBio ? {
        displayName: profile.displayName,
        dateOfBirth: profile.dateOfBirth,
        bio,
      } : {
        displayName: String(fields.get('displayName') ?? '').trim(),
        dateOfBirth: String(fields.get('dateOfBirth') ?? ''),
        bio,
        currentCity: String(fields.get('currentCity') ?? ''),
        hometown: String(fields.get('hometown') ?? ''),
        workplace: String(fields.get('workplace') ?? ''),
        education: String(fields.get('education') ?? ''),
        website: String(fields.get('website') ?? ''),
      })
      onProfileUpdated(updated)
      leaveForm()
    } catch (error) {
      setSaveError(error instanceof ApiError ? error.message : t('unableUpdateProfile'))
    } finally {
      setSaving(false)
    }
  }

  const photoButtonLabel = (kind: ProfilePhotoKind) => uploading?.kind === kind
    ? `${t('uploading')} ${uploading.progress}%`
    : t(kind === 'avatar' ? 'updateProfilePicture' : 'editCoverPhoto')

  const detailFields = [
    { name: 'currentCity', label: t('currentCity'), icon: '📍' },
    { name: 'hometown', label: t('hometown'), icon: '🏡' },
    { name: 'workplace', label: t('workplace'), icon: '💼' },
    { name: 'education', label: t('education'), icon: '🎓' },
    { name: 'website', label: t('profileWebsite'), icon: '🌐', type: 'url' },
    { name: 'dateOfBirth', label: t('dateOfBirth'), icon: '🎂', type: 'date' },
  ] as const
  const overviewFields = [{ name: 'displayName', label: t('displayName'), icon: '👤' }, ...detailFields] as const

  return (
    <AppDialog key={view} title={t(editorTitles[view])} closeLabel={t('close')} closeDisabled={busy} onClose={() => { if (!busy) onClose() }} className="flex max-w-xl flex-col">
      {showOverview ? (
        <div className="mt-4 min-h-0 space-y-3 overflow-y-auto overscroll-contain">
          <section className="flex flex-wrap items-center gap-4 rounded-xl border border-border bg-surface-2/40 p-4">
            <div className="grid size-20 shrink-0 place-items-center overflow-hidden rounded-full bg-primary text-2xl font-bold text-white">
              {profile.avatarUrl ? <img src={resolveProfileImageUrl(profile.avatarUrl)} alt="" className="size-full object-cover" /> : initials}
            </div>
            <div className="min-w-0 flex-1 basis-28">
              <h3 className="font-semibold text-text">{t('profilePicture')}</h3>
              <button type="button" onClick={() => onChoosePhoto('avatar')} disabled={busy} className={`${secondaryButtonClass} mt-2`}>{photoButtonLabel('avatar')}</button>
            </div>
          </section>
          <section className="rounded-xl border border-border bg-surface-2/40 p-4">
            <div className="mb-3 flex flex-wrap items-center justify-between gap-2">
              <h3 className="font-semibold text-text">{t('coverPhoto')}</h3>
              <button type="button" onClick={() => onChoosePhoto('cover')} disabled={busy} className={secondaryButtonClass}>{photoButtonLabel('cover')}</button>
            </div>
            <div className="relative grid aspect-3/1 place-items-center overflow-hidden rounded-lg bg-surface-3">
              {profile.coverUrl ? <img src={resolveProfileImageUrl(profile.coverUrl)} alt="" className="absolute inset-0 size-full object-cover" /> : <span className="text-sm text-text-muted">{t('noCoverPhoto')}</span>}
            </div>
          </section>
          {photoError && <p role="alert" className="rounded-lg bg-danger/10 px-3 py-2 text-sm text-danger">{photoError}</p>}
          <section className="rounded-xl border border-border bg-surface-2/40 p-4">
            <div className="flex flex-wrap items-center justify-between gap-2">
              <h3 className="font-semibold text-text">{t('bio')}</h3>
              <button type="button" onClick={() => setView('bio')} disabled={busy} className={secondaryButtonClass}>{t('editBio')}</button>
            </div>
            <p className="mt-2 whitespace-pre-wrap break-words text-sm text-text-muted">{profile.bio || t('noBioYet')}</p>
          </section>
          <section className="rounded-xl border border-border bg-surface-2/40 p-4">
            <div className="flex flex-wrap items-center justify-between gap-2">
              <h3 className="font-semibold text-text">{t('currentProfileDetails')}</h3>
              <button type="button" onClick={() => setView('details')} disabled={busy} className={secondaryButtonClass}>{t('editDetails')}</button>
            </div>
            <dl className="mt-2 divide-y divide-border text-sm">
              {overviewFields.map(({ name, label, icon }) => {
                const value = profile[name]
                const displayValue = value && name === 'dateOfBirth'
                  ? new Date(value).toLocaleDateString(language === 'vi' ? 'vi-VN' : 'en-US', { timeZone: 'UTC' })
                  : value || t('notSet')

                return (
                  <div key={name} className="relative min-w-0 py-2 pl-12">
                    <dt className="text-text-muted">
                      <span aria-hidden="true" className="absolute top-1/2 left-0 grid size-9 -translate-y-1/2 place-items-center rounded-lg bg-primary/10 text-base">{icon}</span>
                      {label}
                    </dt>
                    <dd className="mt-0.5 wrap-anywhere font-medium text-text">{displayValue}</dd>
                  </div>
                )
              })}
            </dl>
          </section>
        </div>
      ) : (
        <form className="mt-4 flex min-h-0 flex-col" onSubmit={(event) => void saveProfile(event)}>
          <div className="min-h-0 overflow-y-auto overscroll-contain px-0.5 py-1">
            <fieldset disabled={busy} className="grid min-w-0 grid-cols-1 gap-3 text-text sm:grid-cols-2">
              {!editingBio && (
                <label className="space-y-1 text-sm font-medium sm:col-span-2">
                  <span>{t('displayName')}</span>
                  <input name="displayName" required maxLength={maximumDisplayNameLength} defaultValue={profile.displayName} data-dialog-initial-focus="" className={fieldClass} />
                </label>
              )}
              <label className="space-y-1 text-sm font-medium sm:col-span-2">
                <span>{t('bio')}</span>
                <textarea name="bio" rows={3} defaultValue={profile.bio ?? ''} data-dialog-initial-focus={editingBio ? '' : undefined} className={`${fieldClass} resize-y`} />
              </label>
              {!editingBio && detailFields.map((field) => (
                <label key={field.name} className="min-w-0 space-y-1 text-sm font-medium">
                  <span>{field.label}</span>
                  <input
                    name={field.name}
                    type={'type' in field ? field.type : 'text'}
                    required={field.name === 'dateOfBirth'}
                    defaultValue={profile[field.name] ?? ''}
                    list={field.name === 'currentCity' ? cityListId : undefined}
                    className={fieldClass}
                  />
                </label>
              ))}
              {!editingBio && (
                <datalist id={cityListId}>
                  {provinceOptions.map(({ name, searchLabel }) => <option key={name} value={name} label={searchLabel} />)}
                </datalist>
              )}
            </fieldset>
          </div>
          {saveError && <p role="alert" className="mt-3 rounded-lg bg-danger/10 px-3 py-2 text-sm text-danger">{saveError}</p>}
          <div className="mt-4 flex shrink-0 flex-wrap justify-end gap-2 border-t border-border pt-4">
            <button type="button" disabled={busy} onClick={() => { setSaveError(null); leaveForm() }} className={secondaryButtonClass}>{t('cancel')}</button>
            <button type="submit" disabled={busy} className="rounded-lg bg-primary px-4 py-2 text-sm font-semibold text-white hover:bg-primary-dark disabled:opacity-50">{t(saving ? 'saving' : editingBio ? 'save' : 'saveProfile')}</button>
          </div>
        </form>
      )}
    </AppDialog>
  )
}
