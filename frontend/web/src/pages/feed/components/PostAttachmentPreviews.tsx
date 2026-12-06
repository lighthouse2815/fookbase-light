import { usePreferences } from '../../../preferences'
import type { PostAttachment } from './usePostAttachments'

interface PostAttachmentPreviewsProps {
  attachments: readonly PostAttachment[]
  onRemove: (attachment: PostAttachment) => void
  disabled: boolean
}

export default function PostAttachmentPreviews({ attachments, onRemove, disabled }: PostAttachmentPreviewsProps) {
  const { t } = usePreferences()

  return (
    <div className={`grid gap-2 ${attachments.length > 1 ? 'sm:grid-cols-2' : 'grid-cols-1'}`}>
      {attachments.map((attachment, index) => (
        <div key={attachment.previewUrl} className="relative overflow-hidden rounded-lg border border-border bg-surface-2">
          {attachment.file.type.startsWith('image/') ? (
            <img src={attachment.previewUrl} alt={`${t('attachment')} ${index + 1}`} className="max-h-72 w-full object-cover" />
          ) : (
            <video src={attachment.previewUrl} controls preload="metadata" className="max-h-72 w-full" />
          )}
          <button type="button" onClick={() => onRemove(attachment)} disabled={disabled} className="absolute right-2 top-2 h-7 w-7 cursor-pointer rounded-full border border-border bg-surface/90 text-text hover:bg-surface disabled:opacity-60" title={t('removeAttachment')} aria-label={`${t('removeAttachment')} ${index + 1}`}>✕</button>
        </div>
      ))}
    </div>
  )
}
