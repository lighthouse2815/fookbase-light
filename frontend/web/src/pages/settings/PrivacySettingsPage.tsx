import { useEffect, useState } from 'react'
import { ApiError } from '../../api/client'
import { privacyApi, type PrivacySettings } from '../../api/privacy'
import { Mascot } from 'page-mascot'
import { usePreferences } from '../../preferences'

const audienceOptions = ['public', 'friends', 'onlyMe'] as const
const options = {
  defaultPostPrivacy: audienceOptions,
  friendRequestPolicy: ['everyone', 'friendsOfFriends'],
  friendListVisibility: audienceOptions,
  followListVisibility: audienceOptions,
  birthdayVisibility: audienceOptions,
} as const
const settingKeys = Object.keys(options) as (keyof typeof options)[]
const optionIcons = {
  public: '🌐',
  friends: '👥',
  onlyMe: '🔒',
  everyone: '🌐',
  friendsOfFriends: '🤝',
} as const

export default function PrivacySettingsPage() {
  const { t } = usePreferences()
  const [settings, setSettings] = useState<PrivacySettings | null>(null)
  const [draft, setDraft] = useState<Partial<PrivacySettings>>({})
  const [saveStatus, setSaveStatus] = useState<'idle' | 'saving' | 'saved'>('idle')
  const [saveError, setSaveError] = useState<string | null>(null)
  useEffect(() => { void privacyApi.get().then(setSettings) }, [])
  if (!settings) return <main className="mx-auto max-w-2xl p-8 text-text-muted">{t('loading')}</main>

  const changedKeys = settingKeys.filter((key) => (draft[key] ?? settings[key]) !== settings[key])
  const isSaving = saveStatus === 'saving'
  const actionsDisabled = isSaving || changedKeys.length === 0

  const reset = () => {
    setDraft({})
    setSaveStatus('idle')
    setSaveError(null)
  }

  const save = async () => {
    if (actionsDisabled) return

    setSaveStatus('saving')
    setSaveError(null)
    try {
      const changes = Object.fromEntries(changedKeys.map((key) => [key, draft[key]]))
      setSettings(await privacyApi.update(changes))
      setDraft({})
      setSaveStatus('saved')
    } catch (error) {
      setSaveStatus('idle')
      setSaveError(error instanceof ApiError ? error.message : t('unableSavePrivacySettings'))
    }
  }

  return (
    <main className="mx-auto max-w-2xl space-y-6 p-6">
      <div className="flex items-center gap-4">
        <Mascot directions="/mascots/raccoon-directions.webp" reactions="/mascots/raccoon-reactions.webp" size={64} label={t('privacyMascot')} />
        <h1 className="text-2xl font-bold text-text">{t('privacy')}</h1>
      </div>
      <form className="space-y-6" onSubmit={(event) => { event.preventDefault(); void save() }}>
        <fieldset className="min-w-0 space-y-6" disabled={isSaving}>
          {settingKeys.map((key) => (
            <label key={key} className="block rounded-xl border border-border bg-surface p-4 text-text">
              <span className="mb-2 block font-semibold">{t(key)}</span>
              <select className="w-full rounded-lg bg-surface-2 p-2" value={draft[key] ?? settings[key]} onChange={(event) => {
                const value = event.target.value
                setDraft((current) => ({ ...current, [key]: value }))
                setSaveStatus('idle')
                setSaveError(null)
              }}>
                {options[key].map((value) => <option key={value} value={value} aria-label={t(value)}>{optionIcons[value]} {t(value)}</option>)}
              </select>
            </label>
          ))}
        </fieldset>
        <div className="flex justify-end gap-2">
          <button type="button" onClick={reset} disabled={actionsDisabled} className="rounded-xl border border-border bg-surface-2 px-4 py-2 font-bold text-text hover:bg-surface-hover disabled:opacity-60">{t('reset')}</button>
          <button type="submit" disabled={actionsDisabled} className="rounded-xl bg-primary px-4 py-2 font-bold text-white disabled:opacity-60">{t(isSaving ? 'saving' : 'save')}</button>
        </div>
        {saveStatus === 'saved' && <p role="status" className="text-primary-light">{t('privacySettingsSaved')}</p>}
        {saveError && <p role="alert" className="text-danger">{saveError}</p>}
      </form>
    </main>
  )
}
