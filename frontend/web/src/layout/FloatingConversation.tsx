import { useCallback, useEffect, useLayoutEffect, useMemo, useRef, useState } from 'react'
import { createPortal } from 'react-dom'
import { mediaApi, type MediaReadUrl } from '../api/media'
import { messagesApi, type Conversation, type IncomingMessage, type Message } from '../api/messages'
import { resolveProfileImageUrl, usersApi, type UserProfile } from '../api/users'
import { useRealtime } from '../realtime/useRealtime'

const reactionChoices = [
  { type: 'like', emoji: '👍', label: 'Thích' },
  { type: 'love', emoji: '❤️', label: 'Yêu thích' },
  { type: 'haha', emoji: '😂', label: 'Haha' },
  { type: 'wow', emoji: '😮', label: 'Ngạc nhiên' },
  { type: 'sad', emoji: '😢', label: 'Buồn' },
  { type: 'angry', emoji: '😡', label: 'Phẫn nộ' },
] as const

const reactionEmojiMap = new Map<string, { emoji: string; label: string }>(
  reactionChoices.map((choice) => [choice.type, { emoji: choice.emoji, label: choice.label }]),
)

const composerEmojis = ['👍', '❤️', '😂', '😮', '😢', '😡', '🎉', '🙏', '🔥', '💯', '✨', '👋']

function extractClipboardMediaFiles(clipboardData: DataTransfer | null): File[] {
  if (!clipboardData) return []
  const fromItems = Array.from(clipboardData.items ?? [])
    .filter((item) => item.kind === 'file' && (item.type.startsWith('image/') || item.type.startsWith('video/')))
    .map((item) => item.getAsFile())
    .filter((file): file is File => file !== null)
  if (fromItems.length > 0) return fromItems
  return Array.from(clipboardData.files ?? [])
    .filter((file) => file.type.startsWith('image/') || file.type.startsWith('video/'))
}

function PendingMediaThumb({
  file,
  disabled,
  onRemove,
}: {
  file: File
  disabled: boolean
  onRemove: () => void
}) {
  const [previewUrl, setPreviewUrl] = useState<string | null>(null)
  const isVideo = file.type.startsWith('video/')
  const isImage = file.type.startsWith('image/')

  useEffect(() => {
    if (!isImage && !isVideo) return
    const url = URL.createObjectURL(file)
    let active = true
    queueMicrotask(() => {
      if (active) setPreviewUrl(url)
    })
    return () => {
      active = false
      URL.revokeObjectURL(url)
    }
  }, [file, isImage, isVideo])

  return (
    <div className="relative h-14 w-14 shrink-0">
      {previewUrl && isVideo ? (
        <div className="relative h-full w-full overflow-hidden rounded-xl bg-black ring-1 ring-white/15">
          <video src={previewUrl} muted playsInline className="h-full w-full object-cover opacity-80" />
          <span aria-hidden="true" className="absolute inset-0 grid place-items-center text-xs text-white">▶</span>
        </div>
      ) : previewUrl && isImage ? (
        <img
          src={previewUrl}
          alt={file.name || 'Ảnh đính kèm'}
          className="h-full w-full rounded-xl object-cover ring-1 ring-white/15"
        />
      ) : (
        <div className="grid h-full w-full place-items-center rounded-xl bg-surface px-1 text-center text-[10px] text-text-muted ring-1 ring-border">
          <span className="line-clamp-2 break-all">{file.name || 'Tệp'}</span>
        </div>
      )}
      <button
        type="button"
        disabled={disabled}
        onClick={onRemove}
        aria-label={`Xóa ${file.name || 'tệp đính kèm'}`}
        title="Xóa"
        className="absolute -right-1 -top-1 grid h-5 w-5 place-items-center rounded-full border border-border bg-surface text-xs leading-none text-text shadow-md transition-colors hover:bg-surface-hover disabled:opacity-50"
      >
        ×
      </button>
    </div>
  )
}

function sameMessageDay(left: string, right: string) {
  return new Date(left).toDateString() === new Date(right).toDateString()
}

function formatMessageDay(value: string) {
  const date = new Date(value)
  const today = new Date()
  if (date.toDateString() === today.toDateString()) return 'Hôm nay'
  const yesterday = new Date(today)
  yesterday.setDate(today.getDate() - 1)
  if (date.toDateString() === yesterday.toDateString()) return 'Hôm qua'
  return new Intl.DateTimeFormat('vi-VN', { weekday: 'long', day: '2-digit', month: '2-digit', year: 'numeric' }).format(date)
}

function formatMessageClock(value: string) {
  return new Intl.DateTimeFormat('vi-VN', { hour: '2-digit', minute: '2-digit' }).format(new Date(value))
}

function formatMessageFullTime(value: string) {
  return new Intl.DateTimeFormat('vi-VN', { dateStyle: 'medium', timeStyle: 'short' }).format(new Date(value))
}

function getConversationDisplayName(conversation: Conversation, profiles: ReadonlyMap<string, UserProfile>) {
  if (conversation.type === 'group') return conversation.title ?? 'Nhóm không tên'
  return conversation.participantUserId ? profiles.get(conversation.participantUserId)?.displayName ?? 'Người dùng' : 'Cuộc trò chuyện'
}

export function ChatAvatar({ name, avatarUrl, sizeClass, dotClass, showPresence, isOnline }: {
  name: string
  avatarUrl?: string | null
  sizeClass: string
  dotClass: string
  showPresence: boolean
  isOnline: boolean
}) {
  const initials = name.slice(0, 2).toUpperCase()
  return (
    <span className={`relative inline-flex shrink-0 ${sizeClass}`}>
      <span className="flex h-full w-full items-center justify-center overflow-hidden rounded-full bg-primary font-bold text-white">
        {avatarUrl ? <img src={resolveProfileImageUrl(avatarUrl)} alt="" className="h-full w-full object-cover" /> : initials}
      </span>
      {showPresence && (
        <span
          aria-label={isOnline ? 'Đang hoạt động' : 'Ngoại tuyến'}
          title={isOnline ? 'Đang hoạt động' : 'Ngoại tuyến'}
          className={`absolute bottom-0 right-0 rounded-full ring-2 ring-surface ${dotClass} ${isOnline ? 'bg-[#3fb950]' : 'bg-[#6e7480]'}`}
        />
      )}
    </span>
  )
}

interface LightboxImage {
  mediaId: string
  url: string
}

function ChatImageLightbox({
  images,
  initialIndex,
  onClose,
}: {
  images: readonly LightboxImage[]
  initialIndex: number
  onClose: () => void
}) {
  const [currentIndex, setCurrentIndex] = useState(initialIndex)
  const safeIndex = Math.min(Math.max(0, currentIndex), Math.max(0, images.length - 1))
  const activeImage = images[safeIndex]

  useEffect(() => {
    const handleKeyDown = (event: KeyboardEvent) => {
      if (event.key === 'Escape') {
        event.preventDefault()
        onClose()
      } else if (event.key === 'ArrowLeft' && images.length > 1) {
        event.preventDefault()
        setCurrentIndex((index) => (index - 1 + images.length) % images.length)
      } else if (event.key === 'ArrowRight' && images.length > 1) {
        event.preventDefault()
        setCurrentIndex((index) => (index + 1) % images.length)
      }
    }
    window.addEventListener('keydown', handleKeyDown)
    return () => window.removeEventListener('keydown', handleKeyDown)
  }, [images.length, onClose])

  if (!activeImage) return null

  return createPortal(
    <div
      role="dialog"
      aria-modal="true"
      aria-label="Xem ảnh tin nhắn"
      onClick={onClose}
      className="fixed inset-0 z-[120] flex items-center justify-center bg-black/90 p-4 backdrop-blur-xs"
    >
      <div className="fixed inset-x-0 top-0 z-10 flex items-center justify-between px-4 py-3 text-white">
        <span className="rounded-full bg-white/10 px-3 py-1 text-xs font-medium tabular-nums">
          {images.length > 1 ? `${safeIndex + 1} / ${images.length}` : 'Ảnh tin nhắn'}
        </span>
        <button
          type="button"
          autoFocus
          onClick={(event) => {
            event.stopPropagation()
            onClose()
          }}
          aria-label="Đóng xem ảnh"
          className="grid h-10 w-10 place-items-center rounded-full border-0 bg-white/15 text-xl text-white transition-colors hover:bg-white/25"
        >
          ×
        </button>
      </div>
      {images.length > 1 && (
        <button
          type="button"
          onClick={(event) => {
            event.stopPropagation()
            setCurrentIndex((index) => (index - 1 + images.length) % images.length)
          }}
          aria-label="Ảnh trước"
          className="fixed left-3 top-1/2 z-10 grid h-11 w-11 -translate-y-1/2 place-items-center rounded-full border-0 bg-white/15 text-2xl text-white transition-colors hover:bg-white/25 sm:left-5"
        >
          ‹
        </button>
      )}
      <img
        src={activeImage.url}
        alt="Ảnh phóng to"
        onClick={(event) => event.stopPropagation()}
        className="max-h-[86dvh] max-w-[92vw] rounded-lg object-contain shadow-2xl select-none"
      />
      {images.length > 1 && (
        <button
          type="button"
          onClick={(event) => {
            event.stopPropagation()
            setCurrentIndex((index) => (index + 1) % images.length)
          }}
          aria-label="Ảnh tiếp theo"
          className="fixed right-3 top-1/2 z-10 grid h-11 w-11 -translate-y-1/2 place-items-center rounded-full border-0 bg-white/15 text-2xl text-white transition-colors hover:bg-white/25 sm:right-5"
        >
          ›
        </button>
      )}
    </div>,
    document.body,
  )
}

interface ResolvedAttachmentItem {
  mediaId: string
  status: 'loading' | 'ready' | 'error'
  media?: MediaReadUrl
}

function MessageAttachments({
  attachments,
  isMine,
  hasText,
  onOpenLightbox,
}: {
  attachments: readonly { mediaId: string; sortOrder: number }[]
  isMine: boolean
  hasText: boolean
  onOpenLightbox: (images: readonly LightboxImage[], index: number) => void
}) {
  const ordered = useMemo(
    () => [...attachments].sort((a, b) => a.sortOrder - b.sortOrder),
    [attachments],
  )
  const [items, setItems] = useState<Record<string, ResolvedAttachmentItem>>({})

  useEffect(() => {
    let active = true
    for (const attachment of ordered) {
      void messagesApi.getMediaReadUrl(attachment.mediaId)
        .then((result) => {
          if (!active) return
          setItems((current) => ({
            ...current,
            [attachment.mediaId]: { mediaId: attachment.mediaId, status: 'ready', media: result },
          }))
        })
        .catch(() => {
          if (!active) return
          setItems((current) => ({
            ...current,
            [attachment.mediaId]: { mediaId: attachment.mediaId, status: 'error' },
          }))
        })
    }
    return () => { active = false }
  }, [ordered])

  const resolvedList = ordered.map((attachment) => items[attachment.mediaId] ?? { mediaId: attachment.mediaId, status: 'loading' as const })
  const videoItems = resolvedList.filter((item) => item.status === 'ready' && item.media?.mediaType === 'video')
  const nonVideoItems = resolvedList.filter((item) => !(item.status === 'ready' && item.media?.mediaType === 'video'))
  const lightboxImages: LightboxImage[] = nonVideoItems
    .filter((item): item is ResolvedAttachmentItem & { media: MediaReadUrl } => item.status === 'ready' && Boolean(item.media?.url))
    .map((item) => ({ mediaId: item.mediaId, url: item.media.url }))

  const isSingle = nonVideoItems.length === 1
  const gridColsClass = nonVideoItems.length === 2 || nonVideoItems.length === 4 ? 'grid-cols-2' : 'grid-cols-3'

  return (
    <div className={`flex flex-col gap-1 ${hasText ? 'mt-1' : ''} ${isMine ? 'items-end' : 'items-start'}`}>
      {nonVideoItems.length > 0 && (
        isSingle ? (
          (() => {
            const item = nonVideoItems[0]
            if (item.status === 'error') {
              return <span className="rounded-2xl border border-border bg-surface-2 px-3 py-2 text-xs text-text-muted">Không thể tải ảnh đính kèm</span>
            }
            if (item.status !== 'ready' || !item.media) {
              return <span className="block h-36 w-44 animate-pulse rounded-2xl bg-surface-2" aria-label="Đang tải ảnh" />
            }
            return (
              <button
                type="button"
                onClick={() => onOpenLightbox(lightboxImages, 0)}
                aria-label="Xem ảnh lớn"
                className="group/img block overflow-hidden rounded-2xl border border-white/10 bg-surface-2/60 p-0 focus-visible:ring-2 focus-visible:ring-primary"
              >
                <img
                  src={item.media.url}
                  alt="Ảnh đính kèm"
                  onError={() => setItems((current) => ({ ...current, [item.mediaId]: { mediaId: item.mediaId, status: 'error' } }))}
                  className="block max-h-60 max-w-full w-auto rounded-2xl object-contain transition-transform duration-150 group-hover/img:scale-[1.01]"
                />
              </button>
            )
          })()
        ) : (
          <div className={`grid w-[min(15.5rem,100%)] ${gridColsClass} gap-0.5 overflow-hidden rounded-2xl border border-white/10 bg-surface-2/50`}>
            {nonVideoItems.map((item) => {
              if (item.status === 'error') {
                return (
                  <span key={item.mediaId} className="grid aspect-square place-items-center bg-surface-2 p-2 text-center text-[11px] text-text-muted">
                    Lỗi ảnh
                  </span>
                )
              }
              if (item.status !== 'ready' || !item.media) {
                return <span key={item.mediaId} className="aspect-square w-full animate-pulse bg-surface-2" aria-label="Đang tải ảnh" />
              }
              const imageIndex = lightboxImages.findIndex((image) => image.mediaId === item.mediaId)
              return (
                <button
                  key={item.mediaId}
                  type="button"
                  onClick={() => onOpenLightbox(lightboxImages, Math.max(0, imageIndex))}
                  aria-label="Xem ảnh lớn"
                  className="group/img relative aspect-square w-full overflow-hidden border-0 bg-surface-2 p-0 focus-visible:z-10 focus-visible:ring-2 focus-visible:ring-primary"
                >
                  <img
                    src={item.media.url}
                    alt="Ảnh đính kèm"
                    onError={() => setItems((current) => ({ ...current, [item.mediaId]: { mediaId: item.mediaId, status: 'error' } }))}
                    className="h-full w-full object-cover transition-transform duration-150 group-hover/img:scale-105"
                  />
                </button>
              )
            })}
          </div>
        )
      )}
      {videoItems.map((item) => (
        <video
          key={item.mediaId}
          src={item.media!.url}
          controls
          playsInline
          className="max-h-56 w-[min(15.5rem,100%)] rounded-2xl bg-black/50"
        />
      ))}
    </div>
  )
}

function FloatingMessageItem({
  message,
  isMine,
  isGroup,
  preferBelow,
  currentUserId,
  profile,
  initials,
  status,
  onReply,
  onEdit,
  onUnsend,
  onReact,
  onOpenLightbox,
}: {
  message: Message
  isMine: boolean
  isGroup: boolean
  preferBelow: boolean
  currentUserId: string
  profile?: UserProfile
  initials: string
  status: string | null
  onReply: () => void
  onEdit: () => void
  onUnsend: () => void
  onReact: (type: string | null) => Promise<void>
  onOpenLightbox: (images: readonly LightboxImage[], index: number) => void
}) {
  const [showActions, setShowActions] = useState(false)
  const [isUpdatingReaction, setIsUpdatingReaction] = useState(false)
  const ownReaction = message.reactions?.find((reaction) => reaction.userId === currentUserId)?.type

  const groupedReactions = useMemo(() => {
    if (!message.reactions?.length) return []
    const counts = new Map<string, number>()
    for (const reaction of message.reactions) {
      counts.set(reaction.type, (counts.get(reaction.type) ?? 0) + 1)
    }
    return [...counts.entries()].map(([type, count]) => {
      const meta = reactionEmojiMap.get(type)
      return { type, count, emoji: meta?.emoji ?? type, label: meta?.label ?? type, reactedByMe: ownReaction === type }
    })
  }, [message.reactions, ownReaction])

  const changeReaction = async (type: string | null) => {
    if (isUpdatingReaction) return
    setIsUpdatingReaction(true)
    try {
      await onReact(type)
    } finally {
      setIsUpdatingReaction(false)
    }
  }

  return (
    <div
      data-message-id={message.id}
      className={`group relative flex items-end gap-1.5 ${isMine ? 'flex-row-reverse' : 'flex-row'}`}
      title={formatMessageFullTime(message.createdAtUtc)}
      onBlur={(event) => {
        if (!event.currentTarget.contains(event.relatedTarget)) setShowActions(false)
      }}
    >
      {!isMine && (
        <span className="flex h-6 w-6 shrink-0 items-center justify-center overflow-hidden rounded-full bg-primary text-[9px] font-bold text-white">
          {profile?.avatarUrl ? <img src={resolveProfileImageUrl(profile.avatarUrl)} alt="" className="h-full w-full object-cover" /> : initials}
        </span>
      )}
      <div className={`flex max-w-[78%] flex-col ${isMine ? 'items-end' : 'items-start'}`}>
        {message.replyTo && (
          <div className="mb-1 max-w-full truncate rounded-lg border-l-2 border-primary/70 bg-surface-2/80 px-2 py-1 text-[11px] text-text-muted">
            ↪ {message.replyTo.isDeleted ? 'Tin nhắn đã gỡ' : message.replyTo.content ?? 'Tệp đính kèm'}
          </div>
        )}
        {message.story && (
          <div className={`mb-1 flex max-w-full items-center gap-1.5 rounded-xl border px-2.5 py-1.5 text-[11px] ${message.story.isAvailable ? 'border-primary/40 bg-primary/15 text-text' : 'border-border bg-surface-2 text-text-muted'}`}>
            <span>{message.story.isAvailable ? '◉' : '◌'}</span>
            <span className="min-w-0 truncate">
              <strong className="block truncate">{message.story.isAvailable ? 'Story' : 'Story không khả dụng'}</strong>
              <span className="block truncate opacity-80">
                {message.story.isAvailable ? message.story.caption ?? (message.story.mediaType === 'video' ? 'Video Story' : 'Ảnh Story') : 'Story đã hết hạn hoặc không còn quyền xem.'}
              </span>
            </span>
          </div>
        )}
        {message.deletedAtUtc ? (
          <div className="rounded-2xl border border-border bg-surface-2 px-3 py-2 text-sm italic text-text-muted">
            <p>Tin nhắn đã gỡ</p>
          </div>
        ) : (
          <>
            {message.content && (
              <div className={`rounded-2xl px-3 py-2 text-sm ${isMine ? 'rounded-br-md bg-linear-to-br from-violet-600 to-blue-600 text-white' : 'rounded-bl-md bg-surface-2 text-text'}`}>
                <p className="whitespace-pre-wrap break-words">{message.content}</p>
                {message.editedAtUtc && !message.attachments?.length && (
                  <span className="mt-0.5 block text-[10px] opacity-70">(đã chỉnh sửa)</span>
                )}
              </div>
            )}
            {message.attachments?.length ? (
              <MessageAttachments
                attachments={message.attachments}
                isMine={isMine}
                hasText={Boolean(message.content)}
                onOpenLightbox={onOpenLightbox}
              />
            ) : null}
            {message.editedAtUtc && Boolean(message.attachments?.length) && (
              <span className="mt-0.5 block px-1 text-[10px] text-text-light">(đã chỉnh sửa)</span>
            )}
          </>
        )}
        {groupedReactions.length > 0 && (
          <div className="relative z-10 -mt-1.5 flex flex-wrap gap-1 px-1">
            {groupedReactions.map((item) => (
              <button
                key={item.type}
                type="button"
                disabled={isUpdatingReaction}
                title={item.reactedByMe ? `Bỏ ${item.label}` : item.label}
                aria-label={`${item.label} (${item.count})`}
                onClick={() => void changeReaction(item.reactedByMe ? null : item.type)}
                className={`inline-flex items-center gap-0.5 rounded-full border px-1.5 py-0.5 text-[11px] leading-none transition-colors ${item.reactedByMe ? 'border-primary bg-primary/20 text-text' : 'border-border bg-surface text-text-muted hover:bg-surface-2'}`}
              >
                <span>{item.emoji}</span>
                {item.count > 1 && <span className="font-semibold">{item.count}</span>}
              </button>
            ))}
          </div>
        )}
        {status && (
          status === 'Đã xem' && !isGroup ? (
            <span
              className="mt-1 flex h-3.5 w-3.5 items-center justify-center overflow-hidden rounded-full bg-primary text-[7px] font-bold text-white ring-1 ring-bg"
              title={message.readAtUtc ? `Đã xem lúc ${formatMessageFullTime(message.readAtUtc)}` : 'Đã xem'}
              aria-label="Đã xem"
            >
              {profile?.avatarUrl ? <img src={resolveProfileImageUrl(profile.avatarUrl)} alt="" className="h-full w-full object-cover" /> : initials}
            </span>
          ) : (
            <span
              className="mt-0.5 block text-right text-[10px] text-text-muted"
              title={status === 'Đã xem' && message.readAtUtc ? `Đã xem lúc ${formatMessageFullTime(message.readAtUtc)}` : undefined}
            >
              {status}
            </span>
          )
        )}
      </div>
      <div className="flex shrink-0 items-center gap-1 self-center">
        <span className="pointer-events-none hidden text-[10px] text-text-light group-hover:inline group-focus-within:inline">
          {formatMessageClock(message.createdAtUtc)}
        </span>
        {!message.deletedAtUtc && (
          <div>
            <button
              type="button"
              aria-label="Tùy chọn tin nhắn"
              aria-expanded={showActions}
              onClick={() => setShowActions((current) => !current)}
              className={`grid h-6 w-6 place-items-center rounded-full border-0 bg-transparent text-xs text-text-muted transition-opacity hover:bg-surface-2 hover:text-text ${showActions ? 'opacity-100' : 'opacity-0 group-hover:opacity-100 focus-visible:opacity-100'}`}
            >
              ⋯
            </button>
            {showActions && (
              <div className={`absolute z-20 flex items-center gap-1 rounded-full border border-border bg-surface p-1 shadow-xl ${preferBelow ? 'top-full mt-1' : 'bottom-full mb-1'} ${isMine ? 'right-0' : 'left-7'}`}>
                {reactionChoices.map((choice) => (
                  <button
                    key={choice.type}
                    type="button"
                    disabled={isUpdatingReaction}
                    title={ownReaction === choice.type ? `Bỏ ${choice.label}` : choice.label}
                    aria-label={choice.label}
                    onClick={() => {
                      void changeReaction(ownReaction === choice.type ? null : choice.type)
                      setShowActions(false)
                    }}
                    className={`grid h-6 w-6 place-items-center rounded-full border-0 text-sm transition-colors hover:bg-surface-2 ${ownReaction === choice.type ? 'bg-primary/25' : 'bg-transparent'}`}
                  >
                    {choice.emoji}
                  </button>
                ))}
                <span className="mx-0.5 h-4 w-px bg-border" />
                <button
                  type="button"
                  title="Trả lời"
                  aria-label="Trả lời tin nhắn"
                  onClick={() => { onReply(); setShowActions(false) }}
                  className="grid h-6 w-6 place-items-center rounded-full border-0 bg-transparent text-xs text-text-muted hover:bg-surface-2 hover:text-text"
                >
                  ↪
                </button>
                {isMine && (
                  <>
                    <button
                      type="button"
                      title="Sửa"
                      aria-label="Sửa tin nhắn"
                      onClick={() => { onEdit(); setShowActions(false) }}
                      className="grid h-6 w-6 place-items-center rounded-full border-0 bg-transparent text-xs text-text-muted hover:bg-surface-2 hover:text-text"
                    >
                      ✎
                    </button>
                    <button
                      type="button"
                      title="Gỡ"
                      aria-label="Gỡ tin nhắn"
                      onClick={() => { onUnsend(); setShowActions(false) }}
                      className="grid h-6 w-6 place-items-center rounded-full border-0 bg-transparent text-xs text-[#ff8a9b] hover:bg-surface-2"
                    >
                      ×
                    </button>
                  </>
                )}
              </div>
            )}
          </div>
        )}
      </div>
    </div>
  )
}

export default function FloatingConversation({
  conversation,
  profile,
  currentUserId,
  incomingMessages,
  isOnline,
  readAtUpdate,
  draft,
  sending,
  onSend,
  onDraftChange,
  onClose,
  onMinimize,
  onRead,
  onMessageSent,
}: {
  conversation: Conversation
  profile?: UserProfile
  currentUserId: string
  incomingMessages: IncomingMessage[]
  isOnline: boolean
  readAtUpdate?: string
  draft: string
  sending: boolean
  onSend: (content: string, mediaIds?: string[], replyToMessageId?: string) => Promise<Message>
  onDraftChange: (draft: string, expectedDraft?: string) => void
  onClose: () => void
  onMinimize: () => void
  onRead: (conversationId: string, messageId?: string) => Promise<void>
  onMessageSent: (message: Message) => void
}) {
  const [messages, setMessages] = useState<Message[]>([])
  const [isLoading, setIsLoading] = useState(true)
  const [sendingLocally, setIsSending] = useState(false)
  const isSending = sendingLocally || sending
  const [pendingMessage, setPendingMessage] = useState<Message | null>(null)
  const [error, setError] = useState<string | null>(null)
  const viewportRef = useRef<HTMLDivElement>(null)
  const fileInputRef = useRef<HTMLInputElement>(null)
  const [nextOffset, setNextOffset] = useState<number | null>(null)
  const [isLoadingMore, setIsLoadingMore] = useState(false)
  const [hasNewMessages, setHasNewMessages] = useState(false)
  const [replyTo, setReplyTo] = useState<Message | null>(null)
  const [editingMessage, setEditingMessage] = useState<Message | null>(null)
  const [editDraft, setEditDraft] = useState('')
  const [pendingFiles, setPendingFiles] = useState<File[]>([])
  const [showEmojiPicker, setShowEmojiPicker] = useState(false)
  const [showSearch, setShowSearch] = useState(false)
  const [searchQuery, setSearchQuery] = useState('')
  const [searchResults, setSearchResults] = useState<Message[]>([])
  const [isSearching, setIsSearching] = useState(false)
  const [lightbox, setLightbox] = useState<{ images: readonly LightboxImage[]; index: number } | null>(null)
  const [typingProfiles, setTypingProfiles] = useState<ReadonlyMap<string, UserProfile>>(new Map())
  const requestRef = useRef(false)
  const historyLoadedRef = useRef(false)
  const sendRef = useRef(false)
  const mountedRef = useRef(false)
  const generationRef = useRef(0)
  const autoScrollRef = useRef(true)
  const prependScrollRef = useRef<{ top: number; height: number; anchorId?: string; anchorTop?: number } | null>(null)
  const messagesRef = useRef(messages)
  const readPendingRef = useRef(false)
  const readIdsRef = useRef(new Set<string>())
  const lastTypingSentRef = useRef(0)
  const { messagesConnectionStatus, messagesRevision, reconnectMessages, typingUsersByConversation, sendTyping } = useRealtime()
  useLayoutEffect(() => { messagesRef.current = messages }, [messages])
  const name = getConversationDisplayName(conversation, new Map(profile ? [[profile.userId, profile]] : []))
  const initials = name.slice(0, 2).toUpperCase()
  const typingUserIds = useMemo(() => typingUsersByConversation.get(conversation.id) ?? [], [conversation.id, typingUsersByConversation])
  const isTyping = typingUserIds.length > 0

  useEffect(() => {
    const missingIds = typingUserIds.filter((userId) => userId !== profile?.userId && !typingProfiles.has(userId))
    if (!missingIds.length) return
    let active = true
    void Promise.all(missingIds.map((userId) => usersApi.getById(userId).catch(() => null))).then((resolved) => {
      if (!active) return
      const valid = resolved.filter((item): item is UserProfile => item !== null)
      if (!valid.length) return
      setTypingProfiles((current) => {
        const next = new Map(current)
        valid.forEach((item) => next.set(item.userId, item))
        return next
      })
    })
    return () => { active = false }
  }, [profile?.userId, typingProfiles, typingUserIds])

  const activeTypingProfile = typingUserIds.length > 0
    ? (typingUserIds[0] === profile?.userId ? profile : typingProfiles.get(typingUserIds[0]))
    : undefined
  const typingDisplayName = activeTypingProfile?.displayName ?? name
  const typingInitials = typingDisplayName.slice(0, 2).toUpperCase()

  const loadMessages = useCallback(async (offset = 0) => {
    if (requestRef.current) return
    requestRef.current = true
    const generation = generationRef.current
    setError(null)
    if (offset > 0) setIsLoadingMore(true)
    try {
      const page = await messagesApi.getMessages(conversation.id, offset)
      if (!mountedRef.current || generation !== generationRef.current) return
      if (offset > 0 && viewportRef.current) {
        const viewport = viewportRef.current
        const bounds = viewport.getBoundingClientRect()
        const anchor = [...viewport.querySelectorAll<HTMLElement>('[data-message-id]')].find((row) => row.getBoundingClientRect().bottom > bounds.top)
        prependScrollRef.current = { top: viewport.scrollTop, height: viewport.scrollHeight, anchorId: anchor?.dataset.messageId, anchorTop: anchor?.getBoundingClientRect().top }
      }
      setMessages((current) => {
        const incomingIds = new Set(page.items.map((item) => item.id))
        return [...current.filter((item) => !incomingIds.has(item.id)), ...page.items]
          .sort((a, b) => Date.parse(a.createdAtUtc) - Date.parse(b.createdAtUtc) || a.id.localeCompare(b.id))
      })
      if (offset > 0 || !historyLoadedRef.current) {
        const end = page.offset + page.items.length
        setNextOffset(page.items.length > 0 && end < page.total ? end : null)
      }
      historyLoadedRef.current = true
    } catch {
      if (mountedRef.current && generation === generationRef.current) setError('Không thể tải tin nhắn. Hãy thử lại.')
    } finally {
      if (mountedRef.current && generation === generationRef.current) {
        requestRef.current = false
        setIsLoading(false)
        setIsLoadingMore(false)
      }
    }
  }, [conversation.id])

  useEffect(() => {
    mountedRef.current = true
    requestRef.current = false
    historyLoadedRef.current = false
    void Promise.resolve().then(() => { if (mountedRef.current) void loadMessages() })
    return () => { mountedRef.current = false; generationRef.current += 1 }
  }, [loadMessages])

  useEffect(() => {
    const received = incomingMessages.filter((item) => item.conversation.id === conversation.id).map((item) => item.message)
    if (!received.length) return
    void Promise.resolve().then(() => {
      if (!mountedRef.current) return
      const unseen = received.some((message) => !messagesRef.current.some((item) => item.id === message.id))
      if (!autoScrollRef.current && unseen) setHasNewMessages(true)
      setMessages((current) => {
        const additions = received.filter((message) => !current.some((item) => item.id === message.id))
        return [...current, ...additions].sort((a, b) => Date.parse(a.createdAtUtc) - Date.parse(b.createdAtUtc) || a.id.localeCompare(b.id))
      })
    })
  }, [conversation.id, incomingMessages])

  useEffect(() => {
    if (readAtUpdate || messagesRevision > 0 || conversation.lastMessage?.id) {
      void Promise.resolve().then(() => { if (mountedRef.current) void loadMessages() })
    }
  }, [loadMessages, readAtUpdate, messagesRevision, conversation.lastMessage?.id])

  const readVisible = useCallback(function readVisibleMessages(): void {
    const viewport = viewportRef.current
    if (!viewport || document.visibilityState !== 'visible' || readPendingRef.current) return
    const bounds = viewport.getBoundingClientRect()
    const rows = [...viewport.querySelectorAll<HTMLElement>('[data-message-id]')]
    const latest = [...messagesRef.current].reverse().find((message) => {
      if (message.senderUserId === currentUserId || readIdsRef.current.has(message.id)) return false
      const row = rows.find((element) => element.dataset.messageId === message.id)
      if (!row) return false
      const rect = row.getBoundingClientRect()
      return rect.height > 0 && Math.min(rect.bottom, bounds.bottom, window.innerHeight) - Math.max(rect.top, bounds.top, 0) >= Math.min(rect.height, bounds.height) * 0.5
    })
    if (!latest) return
    readPendingRef.current = true
    void onRead(conversation.id, latest.id).then(() => {
      const index = messagesRef.current.findIndex((message) => message.id === latest.id)
      messagesRef.current.slice(0, index + 1).forEach((message) => readIdsRef.current.add(message.id))
      window.requestAnimationFrame(() => { if (mountedRef.current) readVisibleMessages() })
    }).catch(() => { if (mountedRef.current) setError('Chưa thể cập nhật trạng thái đã đọc. Hãy thử lại.') })
      .finally(() => { readPendingRef.current = false })
  }, [conversation.id, currentUserId, onRead])

  useLayoutEffect(() => {
    const viewport = viewportRef.current
    if (!viewport) return
    const previous = prependScrollRef.current
    if (previous) {
      const anchor = [...viewport.querySelectorAll<HTMLElement>('[data-message-id]')].find((row) => row.dataset.messageId === previous.anchorId)
      if (anchor && previous.anchorTop !== undefined) viewport.scrollTop += anchor.getBoundingClientRect().top - previous.anchorTop
      else viewport.scrollTop = previous.top + viewport.scrollHeight - previous.height
      prependScrollRef.current = null
    } else if (autoScrollRef.current) viewport.scrollTop = viewport.scrollHeight
    readVisible()
  }, [isTyping, messages, pendingMessage, readVisible])

  useEffect(() => {
    document.addEventListener('visibilitychange', readVisible)
    return () => document.removeEventListener('visibilitychange', readVisible)
  }, [readVisible])

  const visibleMessages = pendingMessage ? [...messages, pendingMessage] : messages
  const latestOwnMessageId = [...visibleMessages].reverse().find((message) => message.senderUserId === currentUserId && !message.deletedAtUtc)?.id

  const notifyTyping = () => {
    const now = Date.now()
    if (now - lastTypingSentRef.current < 1_500) return
    lastTypingSentRef.current = now
    sendTyping(conversation.id)
  }

  const send = async (event: React.FormEvent<HTMLFormElement>) => {
    event.preventDefault()
    if (editingMessage) {
      const nextContent = editDraft.trim()
      if (!nextContent || isSending) return
      setIsSending(true)
      setError(null)
      try {
        const updated = await messagesApi.editMessage(editingMessage.id, nextContent)
        if (!mountedRef.current) return
        setMessages((current) => current.map((item) => item.id === updated.id ? updated : item))
        setEditingMessage(null)
        setEditDraft('')
      } catch {
        if (mountedRef.current) setError('Không thể sửa tin nhắn.')
      } finally {
        if (mountedRef.current) setIsSending(false)
      }
      return
    }

    const content = draft.trim()
    if ((!content && pendingFiles.length === 0) || sendRef.current || isSending) return
    sendRef.current = true
    autoScrollRef.current = true
    setIsSending(true)
    setError(null)
    const filesToUpload = [...pendingFiles]
    const replyTarget = replyTo
    const temporaryMessage: Message = {
      id: `pending-${crypto.randomUUID()}`,
      conversationId: conversation.id,
      senderUserId: currentUserId,
      content: content || 'Đang tải tệp đính kèm…',
      createdAtUtc: new Date().toISOString(),
      readAtUtc: null,
      attachments: [],
      reactions: [],
      replyTo: replyTarget ? { messageId: replyTarget.id, senderUserId: replyTarget.senderUserId, content: replyTarget.content, type: replyTarget.attachments?.length ? 'media' : 'text', isDeleted: Boolean(replyTarget.deletedAtUtc) } : null,
    }
    setPendingMessage(temporaryMessage)
    try {
      const mediaIds = filesToUpload.length ? await mediaApi.uploadFiles(filesToUpload) : []
      const message = await onSend(content, mediaIds, replyTarget?.id)
      if (!mountedRef.current) return
      setMessages((current) => [...current.filter((item) => item.id !== message.id), message]
        .sort((a, b) => Date.parse(a.createdAtUtc) - Date.parse(b.createdAtUtc) || a.id.localeCompare(b.id)))
      setPendingMessage(null)
      setPendingFiles([])
      setReplyTo(null)
      setShowEmojiPicker(false)
      onDraftChange('', draft)
      onMessageSent(message)
    } catch {
      if (mountedRef.current) {
        setPendingMessage(null)
        setError('Không thể gửi tin nhắn.')
      }
    } finally {
      sendRef.current = false
      if (mountedRef.current) setIsSending(false)
    }
  }

  const updateMessageReaction = async (message: Message, type: string | null) => {
    try {
      const reaction = type ? await messagesApi.react(message.id, type) : null
      if (type === null) await messagesApi.removeReaction(message.id)
      if (!mountedRef.current) return
      setMessages((current) => current.map((item) => {
        if (item.id !== message.id) return item
        const remaining = (item.reactions ?? []).filter((existing) => existing.userId !== currentUserId)
        return { ...item, reactions: reaction ? [...remaining, reaction] : remaining }
      }))
    } catch {
      if (mountedRef.current) setError('Không thể cập nhật cảm xúc.')
    }
  }

  const unsendMessage = async (message: Message) => {
    try {
      await messagesApi.unsendMessage(message.id)
      if (!mountedRef.current) return
      setMessages((current) => current.map((item) => item.id === message.id
        ? { ...item, content: null, attachments: [], reactions: [], deletedAtUtc: new Date().toISOString() }
        : item))
    } catch {
      if (mountedRef.current) setError('Không thể gỡ tin nhắn.')
    }
  }

  const runMessageSearch = async (event: React.FormEvent<HTMLFormElement>) => {
    event.preventDefault()
    const term = searchQuery.trim()
    if (!term) { setSearchResults([]); return }
    setIsSearching(true)
    setError(null)
    try {
      const results = await messagesApi.searchMessages(conversation.id, term)
      if (mountedRef.current) setSearchResults(results)
    } catch {
      if (mountedRef.current) setError('Không thể tìm kiếm tin nhắn.')
    } finally {
      if (mountedRef.current) setIsSearching(false)
    }
  }

  const jumpToMessage = (messageId: string) => {
    const row = viewportRef.current?.querySelector<HTMLElement>(`[data-message-id="${messageId}"]`)
    if (row) {
      row.scrollIntoView({ behavior: 'smooth', block: 'center' })
      setShowSearch(false)
    }
  }

  return (
    <section className="fixed bottom-0 right-3 z-[60] flex h-[min(34rem,calc(100dvh-var(--app-header-height)-0.5rem))] w-[min(23rem,calc(100vw-1rem))] flex-col overflow-hidden rounded-t-xl border border-border bg-surface shadow-2xl sm:right-5" aria-label={`Đoạn chat với ${name}`}>
      <header className="flex shrink-0 items-center gap-2 border-b border-border bg-surface px-3 py-2.5">
        <ChatAvatar name={name} avatarUrl={profile?.avatarUrl} sizeClass="h-9 w-9 text-xs" dotClass="h-2.5 w-2.5" showPresence={conversation.type !== 'group' && Boolean(conversation.participantUserId)} isOnline={isOnline} />
        <span className="min-w-0 flex-1">
          <strong className="block truncate text-sm text-text">{name}</strong>
          <small className="block truncate text-xs text-text-muted">{conversation.type === 'group' ? 'Nhóm trò chuyện' : isOnline ? 'Đang hoạt động' : 'Ngoại tuyến'}</small>
        </span>
        <button type="button" onClick={() => setShowSearch((current) => !current)} className={`grid h-8 w-8 place-items-center rounded-full border-0 text-sm hover:bg-surface-2 ${showSearch ? 'bg-surface-2 text-primary' : 'bg-transparent text-text-muted'}`} title="Tìm trong đoạn chat" aria-label="Tìm trong đoạn chat">⌕</button>
        <button type="button" disabled={isSending} onClick={onMinimize} className="grid h-8 w-8 place-items-center rounded-full border-0 bg-transparent text-lg text-text-muted hover:bg-surface-2" aria-label="Thu nhỏ đoạn chat">−</button>
        <button type="button" disabled={isSending} onClick={onClose} className="grid h-8 w-8 place-items-center rounded-full border-0 bg-transparent text-lg text-text-muted hover:bg-surface-2" aria-label="Đóng đoạn chat">×</button>
      </header>
      {showSearch && (
        <div className="border-b border-border bg-surface-2/60 p-2">
          <form onSubmit={(event) => void runMessageSearch(event)} className="flex gap-1.5">
            <input
              type="search"
              value={searchQuery}
              onChange={(event) => setSearchQuery(event.target.value)}
              placeholder="Tìm tin nhắn…"
              className="min-w-0 flex-1 rounded-full border border-border bg-surface px-3 py-1 text-xs text-text outline-none focus:border-primary"
            />
            <button type="submit" disabled={isSearching} className="rounded-full border-0 bg-primary px-3 py-1 text-xs font-semibold text-white">
              {isSearching ? '…' : 'Tìm'}
            </button>
          </form>
          {searchResults.length > 0 && (
            <div className="mt-1.5 max-h-28 space-y-1 overflow-y-auto">
              {searchResults.map((item) => (
                <button
                  key={item.id}
                  type="button"
                  onClick={() => jumpToMessage(item.id)}
                  className="flex w-full items-center justify-between gap-2 rounded-lg border-0 bg-surface px-2 py-1 text-left text-xs text-text hover:bg-surface-2"
                >
                  <span className="min-w-0 flex-1 truncate">{item.content ?? 'Tệp đính kèm'}</span>
                  <span className="shrink-0 text-[10px] text-text-light">{formatMessageClock(item.createdAtUtc)}</span>
                </button>
              ))}
            </div>
          )}
        </div>
      )}
      {messagesConnectionStatus !== 'connected' && (
        <div role="status" className="flex items-center gap-2 bg-surface-2 px-3 py-2 text-xs text-text-muted">
          {messagesConnectionStatus === 'disconnected' ? 'Tin nhắn trực tiếp đang mất kết nối.' : 'Đang kết nối lại…'}
          {messagesConnectionStatus === 'disconnected' && <button type="button" onClick={() => void reconnectMessages()} className="font-semibold text-primary">Thử lại</button>}
        </div>
      )}
      <div
        ref={viewportRef}
        data-chat-history
        className="flex min-h-0 flex-1 flex-col gap-2 overflow-y-auto bg-bg px-3 py-3"
        aria-busy={isLoading || isLoadingMore}
        onScroll={() => {
          const viewport = viewportRef.current
          if (!viewport) return
          autoScrollRef.current = viewport.scrollHeight - viewport.scrollTop - viewport.clientHeight < 64
          if (autoScrollRef.current) setHasNewMessages(false)
          readVisible()
        }}
      >
        {nextOffset !== null && <button type="button" disabled={isLoadingMore} onClick={() => void loadMessages(nextOffset)} className="shrink-0 rounded-lg border border-border px-3 py-2 text-xs text-text">{isLoadingMore ? 'Đang tải…' : 'Tải tin cũ hơn'}</button>}
        {isLoading && <p className="my-auto text-center text-sm text-text-muted">Đang tải tin nhắn…</p>}
        {!isLoading && messages.length === 0 && !error && <p className="my-auto text-center text-sm text-text-muted">Chưa có tin nhắn. Hãy gửi lời chào.</p>}
        {visibleMessages.map((message, index) => {
          const isMine = message.senderUserId === currentUserId
          const status = message.id !== latestOwnMessageId ? null : message.id === pendingMessage?.id ? 'Đang gửi' : message.readAtUtc ? 'Đã xem' : 'Đã gửi'
          return (
            <div key={message.id}>
              {(index === 0 || !sameMessageDay(visibleMessages[index - 1].createdAtUtc, message.createdAtUtc)) && (
                <p className="my-4 text-center text-[11px] text-text-light">{formatMessageDay(message.createdAtUtc)}</p>
              )}
              <FloatingMessageItem
                message={message}
                isMine={isMine}
                isGroup={conversation.type === 'group'}
                preferBelow={index === 0}
                currentUserId={currentUserId}
                profile={profile}
                initials={initials}
                status={status}
                onReply={() => { setEditingMessage(null); setReplyTo(message) }}
                onEdit={() => { setReplyTo(null); setEditingMessage(message); setEditDraft(message.content ?? '') }}
                onUnsend={() => void unsendMessage(message)}
                onReact={(type) => updateMessageReaction(message, type)}
                onOpenLightbox={(images, imageIndex) => setLightbox({ images, index: imageIndex })}
              />
            </div>
          )
        })}
        {isTyping && (
          <div
            role="status"
            aria-live="polite"
            aria-label={`${typingDisplayName} đang nhập`}
            className="flex items-end gap-1.5"
          >
            <span className="flex h-6 w-6 shrink-0 items-center justify-center overflow-hidden rounded-full bg-primary text-[9px] font-bold text-white">
              {activeTypingProfile?.avatarUrl ? (
                <img src={resolveProfileImageUrl(activeTypingProfile.avatarUrl)} alt="" className="h-full w-full object-cover" />
              ) : (
                typingInitials
              )}
            </span>
            <div className="inline-flex items-center gap-1 rounded-2xl rounded-bl-md bg-surface-2 px-3 py-2.5">
              <span className="chat-typing-dot" />
              <span className="chat-typing-dot" />
              <span className="chat-typing-dot" />
            </div>
          </div>
        )}
      </div>
      {hasNewMessages && (
        <button type="button" onClick={() => { if (viewportRef.current) viewportRef.current.scrollTop = viewportRef.current.scrollHeight; autoScrollRef.current = true; setHasNewMessages(false); readVisible() }} className="self-center rounded-full border border-border bg-surface-2 px-4 py-2 text-xs text-text">
          Có tin nhắn mới ↓
        </button>
      )}
      {error && (
        <p role="alert" className="border-t border-border bg-[#e41e3f]/10 px-3 py-2 text-xs text-[#ff8a9b]">
          {error} <button type="button" onClick={() => { readVisible(); void loadMessages() }} className="font-semibold underline">Thử lại</button>
        </p>
      )}
      {replyTo && (
        <div className="flex items-center justify-between gap-2 border-t border-border bg-surface-2/70 px-3 py-1.5 text-xs text-text-muted">
          <span className="min-w-0 truncate">Đang trả lời: <strong className="text-text">{replyTo.content ?? 'Tệp đính kèm'}</strong></span>
          <button type="button" onClick={() => setReplyTo(null)} aria-label="Hủy trả lời" className="border-0 bg-transparent text-sm text-text-muted hover:text-text">×</button>
        </div>
      )}
      {editingMessage && (
        <div className="flex items-center justify-between gap-2 border-t border-border bg-surface-2/70 px-3 py-1.5 text-xs text-text-muted">
          <span className="min-w-0 truncate">Đang chỉnh sửa tin nhắn</span>
          <button type="button" onClick={() => { setEditingMessage(null); setEditDraft('') }} aria-label="Hủy sửa" className="border-0 bg-transparent text-sm text-text-muted hover:text-text">×</button>
        </div>
      )}
      {showEmojiPicker && (
        <div className="flex flex-wrap gap-1 border-t border-border bg-surface-2/80 px-2.5 py-2">
          {composerEmojis.map((emoji) => (
            <button
              key={emoji}
              type="button"
              onClick={() => {
                if (editingMessage) setEditDraft((current) => `${current}${emoji}`)
                else onDraftChange(`${draft}${emoji}`)
              }}
              className="grid h-7 w-7 place-items-center rounded-lg border-0 bg-transparent text-base hover:bg-surface"
            >
              {emoji}
            </button>
          ))}
        </div>
      )}
      <form
        onSubmit={(event) => void send(event)}
        onPaste={(event) => {
          if (editingMessage || isSending) return
          const mediaFiles = extractClipboardMediaFiles(event.clipboardData)
          if (!mediaFiles.length) return
          event.preventDefault()
          setPendingFiles((current) => [...current, ...mediaFiles].slice(0, 6))
        }}
        className="flex shrink-0 items-end gap-1.5 border-t border-border bg-surface p-2"
      >
        <input
          ref={fileInputRef}
          type="file"
          multiple
          accept="image/*,video/*"
          className="sr-only"
          onChange={(event) => {
            const files = Array.from(event.target.files ?? [])
            event.currentTarget.value = ''
            if (files.length) setPendingFiles((current) => [...current, ...files].slice(0, 6))
          }}
        />
        {!editingMessage && (
          <button
            type="button"
            disabled={isSending}
            onClick={() => fileInputRef.current?.click()}
            aria-label="Đính kèm ảnh hoặc video"
            title="Đính kèm ảnh hoặc video"
            className="mb-0.5 grid h-8 w-8 shrink-0 place-items-center rounded-full border-0 bg-transparent text-base text-primary hover:bg-surface-2 disabled:opacity-50"
          >
            +
          </button>
        )}
        <button
          type="button"
          disabled={isSending}
          onClick={() => setShowEmojiPicker((current) => !current)}
          aria-label="Chèn emoji"
          title="Chèn emoji"
          className={`mb-0.5 grid h-8 w-8 shrink-0 place-items-center rounded-full border-0 text-base hover:bg-surface-2 disabled:opacity-50 ${showEmojiPicker ? 'bg-surface-2 text-primary' : 'bg-transparent text-text-muted'}`}
        >
          ☺
        </button>
        <div className="min-w-0 flex-1 rounded-2xl bg-surface-2 px-3 py-1.5 transition-shadow focus-within:ring-2 focus-within:ring-primary">
          {!editingMessage && pendingFiles.length > 0 && (
            <div className="flex items-center gap-2 overflow-x-auto pb-2 pt-1">
              {pendingFiles.map((file, index) => (
                <PendingMediaThumb
                  key={`${file.name}-${file.size}-${file.lastModified}-${index}`}
                  file={file}
                  disabled={isSending}
                  onRemove={() => setPendingFiles((current) => current.filter((_, itemIndex) => itemIndex !== index))}
                />
              ))}
              {pendingFiles.length < 6 && (
                <button
                  type="button"
                  disabled={isSending}
                  onClick={() => fileInputRef.current?.click()}
                  aria-label="Thêm ảnh hoặc video"
                  title="Thêm ảnh hoặc video"
                  className="grid h-14 w-14 shrink-0 place-items-center rounded-xl border border-dashed border-border bg-surface/60 text-xl text-text-muted transition-colors hover:bg-surface hover:text-text disabled:opacity-50"
                >
                  +
                </button>
              )}
            </div>
          )}
          <input
            value={editingMessage ? editDraft : draft}
            onChange={(event) => {
              if (editingMessage) setEditDraft(event.target.value)
              else {
                onDraftChange(event.target.value)
                notifyTyping()
              }
            }}
            aria-label={editingMessage ? 'Sửa tin nhắn' : 'Nhập tin nhắn'}
            placeholder={editingMessage ? 'Nhập nội dung mới' : 'Aa'}
            disabled={isSending}
            className="w-full border-0 bg-transparent py-0.5 text-sm text-text outline-none placeholder:text-text-light disabled:opacity-60"
          />
        </div>
        <button
          type="submit"
          disabled={(editingMessage ? !editDraft.trim() : (!draft.trim() && pendingFiles.length === 0)) || isSending}
          className="mb-0.5 rounded-full border-0 bg-primary px-3 py-2 text-sm font-semibold text-white disabled:cursor-not-allowed disabled:opacity-60"
        >
          {editingMessage ? 'Lưu' : 'Gửi'}
        </button>
      </form>
      {lightbox && (
        <ChatImageLightbox
          images={lightbox.images}
          initialIndex={lightbox.index}
          onClose={() => setLightbox(null)}
        />
      )}
    </section>
  )
}
