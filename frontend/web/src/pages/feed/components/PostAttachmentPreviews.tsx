import { useState } from 'react'
import { usePreferences } from '../../../preferences'
import type { PostAttachment } from './usePostAttachments'

interface PostAttachmentPreviewsProps {
  attachments: readonly PostAttachment[]
  onRemove: (attachment: PostAttachment) => void
  disabled: boolean
}

export default function PostAttachmentPreviews({ attachments, onRemove, disabled }: PostAttachmentPreviewsProps) {
  const { t } = usePreferences()
  const [showAll, setShowAll] = useState(false)
  const remaining = Math.max(0, attachments.length - 5)
  const isExpanded = showAll && remaining > 0
  const visibleAttachments = isExpanded ? attachments : attachments.slice(0, 5)

  return (
    <div className="space-y-2">
      <div className="grid grid-cols-6 gap-1 overflow-hidden rounded-lg">
        {visibleAttachments.map((attachment, index) => {
          const single = visibleAttachments.length === 1
          const threePerRow = visibleAttachments.length === 3 || (visibleAttachments.length >= 5 && index >= 2)
          const tileClass = single ? 'col-span-6' : threePerRow ? 'col-span-2 aspect-square' : 'col-span-3 aspect-square'
          const showRemaining = !isExpanded && remaining > 0 && index === 4
          const mediaClass = single ? 'max-h-80 object-contain' : 'h-full object-cover'
          return (
            <div key={attachment.previewUrl} className={`${tileClass} relative min-w-0 overflow-hidden bg-surface-2`}>
              {attachment.file.type.startsWith('image/') ? (
                <img src={attachment.previewUrl} alt={`${t('attachment')} ${index + 1}`} className={`block w-full ${mediaClass}`} />
              ) : (
                <video src={attachment.previewUrl} controls={!showRemaining} preload="metadata" className={`block w-full ${mediaClass}`} />
              )}
              {showRemaining && (
                <button type="button" onClick={() => setShowAll(true)} aria-label={`${t('viewRemainingAttachments')} (${remaining})`}
                  className="absolute inset-0 grid place-items-center bg-black/55 text-2xl font-bold text-white hover:bg-black/65 focus-visible:outline-2 focus-visible:-outline-offset-2 focus-visible:outline-white sm:text-4xl">
                  +{remaining}
                </button>
              )}
              <button type="button" onClick={() => onRemove(attachment)} disabled={disabled} className="absolute right-2 top-2 grid size-8 cursor-pointer place-items-center rounded-full bg-black/75 text-white hover:bg-black focus-visible:outline-2 focus-visible:outline-white disabled:opacity-60" title={t('removeAttachment')} aria-label={`${t('removeAttachment')} ${index + 1}`}>✕</button>
            </div>
          )
        })}
      </div>
      {isExpanded && <button type="button" onClick={() => setShowAll(false)} className="text-sm font-semibold text-primary hover:underline">{t('collapseAttachmentPreviews')}</button>}
    </div>
  )
}
