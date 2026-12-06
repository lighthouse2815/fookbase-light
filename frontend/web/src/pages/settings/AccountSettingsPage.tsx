import { useId, useState, type FormEvent } from 'react'
import { useQuery, useQueryClient } from '@tanstack/react-query'
import { authApi, type AuthenticatedUser, type ContactChangeChallenge } from '../../api/auth'
import { ApiError } from '../../api/client'
import { getAuthSession, saveAuthSession } from '../../auth/session'
import { useAuth } from '../../auth/useAuth'
import { usePreferences } from '../../preferences'
import AppDialog from '../../shared/components/AppDialog'
import { showToast } from '../../shared/toastState'

const accountFields = ['username', 'email', 'phoneNumber'] as const
type AccountField = typeof accountFields[number]

const fields = {
  username: { label: 'username', edit: 'changeUsername', type: 'text', autoComplete: 'username', maxLength: 256 },
  email: { label: 'emailAddress', edit: 'changeEmail', type: 'email', autoComplete: 'email', maxLength: 256 },
  phoneNumber: { label: 'phoneNumber', edit: 'changePhoneNumber', type: 'tel', autoComplete: 'tel', maxLength: 32 },
} as const

const inputClass = 'w-full rounded-lg border border-border bg-surface-2 px-3 py-2 text-text focus-visible:outline-2 focus-visible:outline-primary disabled:opacity-60'
const secondaryButtonClass = 'rounded-lg bg-surface-2 px-4 py-2 text-sm font-semibold text-text hover:bg-surface-3 disabled:opacity-60'

function AccountEditDialog({ field, previousValue, removing, onClose, onSaved }: {
  field: AccountField
  previousValue: string | null
  removing: boolean
  onClose: () => void
  onSaved: (updated: AuthenticatedUser) => Promise<void>
}) {
  const { language, t } = usePreferences()
  const config = fields[field]
  const guidanceId = useId()
  const [value, setValue] = useState(previousValue ?? '')
  const [code, setCode] = useState('')
  const [step, setStep] = useState<{ phase: 'current' | 'destination'; challenge: ContactChangeChallenge } | null>(null)
  const [isSubmitting, setIsSubmitting] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const target = value.trim()
  const canSubmit = !isSubmitting && (step ? code.length === 6 : removing || target.length > 0 && target !== previousValue)
  const action = step?.phase === 'current'
    ? 'verifyCode'
    : step || field === 'username' ? removing ? 'remove' : 'save' : 'sendVerificationCode'
  const expiresAt = step && new Date(step.challenge.expiresAtUtc).toLocaleTimeString(language, { hour: '2-digit', minute: '2-digit' })

  const submit = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault()
    if (!canSubmit) return
    setIsSubmitting(true)
    setError(null)
    try {
      if (step?.phase === 'current') {
        const challenge = await authApi.verifyCurrentContact(step.challenge.challengeId, code)
        setStep({ phase: 'destination', challenge })
        setCode('')
      } else if (step) {
        await onSaved(await authApi.confirmContactChange(step.challenge.challengeId, code))
      } else if (field === 'username') {
        await onSaved(await authApi.changeUsername(target))
      } else {
        const challenge = removing
          ? await authApi.startContactRemoval(field === 'email' ? 'email' : 'phone')
          : await (field === 'email' ? authApi.startEmailChange(target) : authApi.startPhoneChange(target))
        setStep({ phase: challenge.requiresCurrentVerification ? 'current' : 'destination', challenge })
      }
    } catch (reason) {
      setError(reason instanceof ApiError ? reason.message : t('unableSaveAccountInformation'))
    } finally {
      setIsSubmitting(false)
    }
  }

  const close = () => { if (!isSubmitting) onClose() }

  return (
    <AppDialog title={t(removing ? field === 'email' ? 'removeAccountEmail' : 'removeAccountPhone' : config.edit)} onClose={close} closeLabel={t('close')} closeDisabled={isSubmitting}>
      <form onSubmit={(event) => void submit(event)} className="mt-4 space-y-4" aria-busy={isSubmitting}>
        {step ? (
          <>
            <p id={guidanceId} role="status" className="break-words text-sm text-text-muted">
              {step.phase === 'destination' && !removing
                ? t('newContactCode').replace('{contact}', () => target)
                : t(step.challenge.verificationChannel === 'email' ? 'currentEmailCode' : 'currentSmsCode')}
              <span className="mt-1 block">{t('contactCodeExpiresAt').replace('{time}', expiresAt ?? '')}</span>
            </p>
            <label className="block space-y-1.5 text-sm font-semibold text-text">
              <span>{t('verificationCode')}</span>
              <input key={step.phase} required autoFocus disabled={isSubmitting} aria-describedby={guidanceId} name="code" inputMode="numeric" autoComplete="one-time-code" maxLength={6} value={code}
                onChange={(event) => { setCode(event.target.value.replace(/\D/g, '')); setError(null) }} className={inputClass} />
            </label>
          </>
        ) : removing ? (
          <p className="text-sm text-text-muted">{t('removeContactVerification')}</p>
        ) : (
          <label className="block space-y-1.5 text-sm font-semibold text-text">
            <span>{t(config.label)}</span>
            <input data-dialog-initial-focus required disabled={isSubmitting} name={field} type={config.type} autoComplete={config.autoComplete} autoCapitalize="none" spellCheck={false} maxLength={config.maxLength} value={value}
              onChange={(event) => { setValue(event.target.value); setError(null) }} className={inputClass} />
          </label>
        )}
        {error && <p role="alert" className="text-sm text-danger">{error}</p>}
        <div className="flex flex-wrap justify-end gap-2">
          {step ? (
            <button type="button" onClick={() => { setStep(null); setCode(''); setError(null) }} disabled={isSubmitting} className={secondaryButtonClass}>{t('restartContactChange')}</button>
          ) : (
            <button type="button" onClick={close} disabled={isSubmitting} className={secondaryButtonClass}>{t('cancel')}</button>
          )}
          <button type="submit" disabled={!canSubmit} className="rounded-lg bg-primary px-4 py-2 text-sm font-semibold text-white hover:brightness-110 disabled:opacity-60">{t(isSubmitting ? 'pleaseWait' : action)}</button>
        </div>
      </form>
    </AppDialog>
  )
}

export default function AccountSettingsPage() {
  const { session } = useAuth()
  const { t } = usePreferences()
  const cache = useQueryClient()
  const [editing, setEditing] = useState<{ field: AccountField; removing: boolean } | null>(null)
  const queryKey = ['account-information', session?.user.id] as const
  const { data: account, isError, refetch } = useQuery({
    queryKey,
    queryFn: ({ signal }) => authApi.getCurrentUser({ signal }),
    enabled: Boolean(session),
  })
  const hasVerifiedContact = Boolean(account?.email && account.emailConfirmed || account?.phoneNumber && account.phoneNumberConfirmed)

  const saveAccount = async (updated: AuthenticatedUser) => {
    await cache.cancelQueries({ queryKey, exact: true })
    cache.setQueryData(queryKey, updated)
    const currentSession = getAuthSession()
    if (currentSession?.user.id === updated.id) saveAuthSession({ ...currentSession, user: updated })
    setEditing(null)
    showToast(t('accountInformationSaved'), 'success')
  }

  return (
    <section className="mx-auto max-w-2xl space-y-5 p-4 text-text sm:p-6">
      <h1 className="text-2xl font-bold">{t('accountInformation')}</h1>
      {account ? (
        <>
          <div className="divide-y divide-border rounded-xl border border-border bg-surface">
            {accountFields.map((field) => {
              const config = fields[field]
              const value = account[field]
              const verified = field === 'email' ? account.emailConfirmed : account.phoneNumberConfirmed
              return (
                <div key={field} className="flex items-center justify-between gap-4 p-4 sm:px-5">
                  <div className="min-w-0 space-y-1">
                    <h2 className="text-sm font-semibold">{t(config.label)}</h2>
                    <p className="break-words text-sm text-text-muted">{value || t('notSet')}</p>
                    {field !== 'username' && value && <p className={`text-xs ${verified ? 'text-secondary' : 'text-text-muted'}`}>{t(verified ? 'verifiedContact' : 'unverifiedContact')}</p>}
                  </div>
                  <div className="flex shrink-0 flex-wrap gap-2">
                    <button type="button" onClick={() => setEditing({ field, removing: false })} disabled={field !== 'username' && Boolean(value) && !hasVerifiedContact} aria-label={t(value ? config.edit : 'addContact')} className={secondaryButtonClass}>{t(value ? 'edit' : 'addContact')}</button>
                    {field !== 'username' && value && <button type="button" onClick={() => setEditing({ field, removing: true })} disabled={field === 'email' ? !account.phoneNumber || !account.phoneNumberConfirmed : !account.email || !account.emailConfirmed} aria-label={t(field === 'email' ? 'removeAccountEmail' : 'removeAccountPhone')} className={secondaryButtonClass}>{t('remove')}</button>}
                  </div>
                </div>
              )
            })}
          </div>
          {(account.email || account.phoneNumber) && <p className="text-sm text-text-muted">{t('removeContactVerification')}</p>}
          {editing && <AccountEditDialog field={editing.field} removing={editing.removing} previousValue={account[editing.field]} onClose={() => setEditing(null)} onSaved={saveAccount} />}
        </>
      ) : isError ? (
        <div className="flex flex-wrap items-center gap-3 rounded-xl border border-border bg-surface p-4">
          <p role="alert" className="text-sm text-danger">{t('unableLoadAccountInformation')}</p>
          <button type="button" onClick={() => void refetch()} className={secondaryButtonClass}>{t('retry')}</button>
        </div>
      ) : <p role="status" className="text-sm text-text-muted">{t('loading')}</p>}
    </section>
  )
}
