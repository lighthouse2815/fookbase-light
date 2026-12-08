import { useId, useState } from 'react'
import { usePreferences } from './preferences'

export default function SuspensionDurationField() {
  const { t } = usePreferences()
  const durationId = useId()
  const hintId = `${durationId}-hint`
  const [invalid, setInvalid] = useState(false)

  return <div className="grid gap-1.5 text-sm">
    <label htmlFor={durationId} className="font-semibold">{t('accountSuspensionDuration')}</label>
    <input id={durationId} type="number" name="durationHours" min={1} max={8760} step={1} defaultValue={24}
      required aria-describedby={hintId} aria-invalid={invalid || undefined}
      onInvalid={(event) => {
        event.preventDefault()
        setInvalid(true)
        event.currentTarget.focus()
      }}
      onChange={(event) => { if (invalid) setInvalid(!event.currentTarget.validity.valid) }}
      className={`w-full rounded-lg border bg-surface-2 px-3 py-2.5 ${invalid ? 'border-danger' : 'border-border'}`} />
    {invalid ? <p id={hintId} role="alert" className="text-xs text-danger">{t('accountSuspensionRange')}</p>
      : <span id={hintId} className="text-xs text-text-muted">{t('accountSuspensionRange')}</span>}
  </div>
}
