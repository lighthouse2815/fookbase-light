import { HubConnectionBuilder, HubConnectionState, LogLevel } from '@microsoft/signalr'
import { Fragment, useCallback, useEffect, useId, useLayoutEffect, useMemo, useRef, useState } from 'react'
import { createPortal } from 'react-dom'
import { attachBrandIconHover } from '../../shared/brandIconHover.mts'
import LoginPage from './LoginPage'
import { conversationTime, messageClock, messageDay, messageFullTime, sameMessageDay } from './messageTime'
import {
  ApiError,
  apiBaseUrl,
  authApi,
  clearSession,
  getSession,
  messengerApi,
  resolveApiUrl,
  searchApi,
  type AuthSession,
  type Conversation,
  type Message,
  type PagedResponse,
  type Participant,
  type UserProfile,
} from './api'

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

function displayConversation(conversation: Conversation, profiles?: ReadonlyMap<string, UserProfile>) {
  if (conversation.type === 'group') return conversation.title ?? 'Nhóm không tên'
  return conversation.participantUserId
    ? profiles?.get(conversation.participantUserId)?.displayName ?? 'Người dùng'
    : 'Cuộc trò chuyện'
}

function messageSummary(message: Message | null) {
  if (!message) return 'Bắt đầu trò chuyện'
  if (message.deletedAtUtc) return 'Tin nhắn đã gỡ'
  if (message.story) return message.story.isAvailable ? 'Đã trả lời Story' : 'Story không khả dụng'
  return message.content ?? (message.attachments?.length ? 'Đã gửi media' : 'Bắt đầu trò chuyện')
}

function upsertMessage(items: Message[], message: Message) {
  const index = items.findIndex((item) => item.id === message.id)
  const next = index < 0 ? [...items, message] : items.map((item) => item.id === message.id ? message : item)
  return next.sort((left, right) => Date.parse(left.createdAtUtc) - Date.parse(right.createdAtUtc) || left.id.localeCompare(right.id))
}

function Modal({ title, onClose, children }: { title: string; onClose: () => void; children: React.ReactNode }) {
  useEffect(() => {
    const closeOnEscape = (event: KeyboardEvent) => { if (event.key === 'Escape') onClose() }
    window.addEventListener('keydown', closeOnEscape)
    return () => window.removeEventListener('keydown', closeOnEscape)
  }, [onClose])

  return <div className="modal-backdrop" role="presentation" onMouseDown={onClose}><section className="modal" role="dialog" aria-modal="true" aria-label={title} onMouseDown={(event) => event.stopPropagation()}><header><h2>{title}</h2><button type="button" aria-label={`Đóng ${title}`} onClick={onClose}>×</button></header>{children}</section></div>
}

interface ConversationDraft { content: string; files: File[] }
const emptyDraft: ConversationDraft = { content: '', files: [] }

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

function PendingMediaThumb({ file, disabled, onRemove }: { file: File; disabled: boolean; onRemove: () => void }) {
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
    <div className="pending-media-item">
      {previewUrl && isVideo ? (
        <div className="pending-media-video">
          <video src={previewUrl} muted playsInline />
          <span aria-hidden="true" className="pending-media-play">▶</span>
        </div>
      ) : previewUrl && isImage ? (
        <img src={previewUrl} alt={file.name || 'Ảnh đính kèm'} className="pending-media-img" />
      ) : (
        <span className="pending-media-fallback">{file.name || 'Tệp'}</span>
      )}
      <button
        type="button"
        className="pending-media-remove"
        disabled={disabled}
        aria-label={`Xóa ${file.name || 'tệp đính kèm'}`}
        title="Xóa"
        onClick={onRemove}
      >
        ×
      </button>
    </div>
  )
}

interface ComposerProps {
  conversationId: string
  draft: ConversationDraft
  sending: boolean
  onDraftChange: (draft: ConversationDraft) => void
  replyTo: Message | null
  onCancelReply: () => void
  onSend: (content: string, files: File[]) => Promise<void>
  onTyping: () => void
}

function Composer({ conversationId, draft, sending, onDraftChange, replyTo, onCancelReply, onSend, onTyping }: ComposerProps) {
  const { content, files } = draft
  const [busy, setBusy] = useState(false)
  const busyRef = useRef(false)
  const isBusy = busy || sending
  const [sendError, setSendError] = useState<string | null>(null)
  const [showEmojiPicker, setShowEmojiPicker] = useState(false)
  const inputRef = useRef<HTMLInputElement>(null)
  const send = async () => {
    if (busyRef.current || sending || (!content.trim() && files.length === 0)) return
    busyRef.current = true
    setBusy(true)
    setSendError(null)
    try {
      await onSend(content.trim(), files)
    } catch (reason) {
      setSendError(reason instanceof ApiError ? reason.message : 'Không thể gửi tin nhắn. Nội dung vẫn được giữ để gửi lại.')
    } finally {
      busyRef.current = false
      setBusy(false)
    }
  }
  const appendFiles = (incoming: readonly File[]) => {
    if (!incoming.length) return
    onDraftChange({ content, files: [...files, ...incoming].slice(0, 6) })
  }
  const handlePaste = (event: React.ClipboardEvent<HTMLElement>) => {
    if (isBusy) return
    const mediaFiles = extractClipboardMediaFiles(event.clipboardData)
    if (!mediaFiles.length) return
    event.preventDefault()
    appendFiles(mediaFiles)
  }
  return <div className="composer" onPaste={handlePaste}>
    {sendError && <p className="alert" role="alert">{sendError}</p>}
    {replyTo && <div className="replying">Đang trả lời: {replyTo.content ?? 'Tin nhắn đã gỡ'} <button onClick={onCancelReply}>×</button></div>}
    <div className="composer-row">
      <input ref={inputRef} type="file" accept="image/jpeg,image/png,image/webp,video/mp4,video/webm" multiple hidden disabled={isBusy} onChange={(event) => { appendFiles(Array.from(event.target.files ?? [])); event.currentTarget.value = '' }} />
      <div className="composer-tools"><button className="composer-tool" type="button" title="Đính kèm ảnh hoặc video" aria-label="Đính kèm ảnh hoặc video" disabled={isBusy} onClick={() => inputRef.current?.click()}>▣</button><button className="composer-tool" type="button" title="Gửi ảnh" aria-label="Gửi ảnh" disabled={isBusy} onClick={() => inputRef.current?.click()}>▧</button><span className="composer-gif" aria-hidden="true">GIF</span></div>
      <div className="composer-input-box">
        {files.length > 0 && (
          <div className="pending-media-strip">
            {files.map((file, index) => (
              <PendingMediaThumb
                key={`${file.name}-${file.size}-${file.lastModified}-${index}`}
                file={file}
                disabled={isBusy}
                onRemove={() => onDraftChange({ content, files: files.filter((_, itemIndex) => itemIndex !== index) })}
              />
            ))}
            {files.length < 6 && (
              <button
                type="button"
                className="pending-media-add"
                disabled={isBusy}
                aria-label="Thêm ảnh hoặc video"
                title="Thêm ảnh hoặc video"
                onClick={() => inputRef.current?.click()}
              >
                +
              </button>
            )}
          </div>
        )}
        <div className="composer-textarea-row">
          <textarea value={content} rows={1} disabled={isBusy} placeholder="Aa" aria-label="Nhập tin nhắn" onChange={(event) => { onDraftChange({ content: event.target.value, files }); onTyping() }} onKeyDown={(event) => { if (event.key === 'Enter' && !event.shiftKey && !event.nativeEvent.isComposing) { event.preventDefault(); void send() } }} />
          <button className="composer-tool emoji-tool" type="button" title="Biểu tượng cảm xúc" aria-label="Biểu tượng cảm xúc" aria-expanded={showEmojiPicker} disabled={isBusy} onClick={() => setShowEmojiPicker((current) => !current)}>☺</button>
        </div>
      </div>
      <button className="primary send" aria-label="Gửi tin nhắn" disabled={isBusy || (!content.trim() && files.length === 0)} onClick={() => void send()}>{content.trim() || files.length ? '➤' : '👍'}</button>
    </div>
    {showEmojiPicker && <div className="emoji-picker" role="dialog" aria-label="Chọn biểu tượng cảm xúc">{composerEmojis.map((emoji) => <button key={emoji} type="button" disabled={isBusy} onClick={() => { onDraftChange({ content: `${content}${emoji}`, files }); setShowEmojiPicker(false) }}>{emoji}</button>)}</div>}
    <span className="sr-only">Conversation {conversationId}</span>
  </div>
}

interface SeenReader {
  userId: string
  name: string
  avatarUrl?: string | null
  readAtUtc?: string | null
}

interface LightboxImage {
  mediaId: string
  url: string
}

function ChatImageLightbox({ images, initialIndex, onClose }: { images: readonly LightboxImage[]; initialIndex: number; onClose: () => void }) {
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
    <div className="chat-lightbox" role="dialog" aria-modal="true" aria-label="Xem ảnh tin nhắn" onClick={onClose}>
      <div className="chat-lightbox-header">
        <span className="chat-lightbox-counter">
          {images.length > 1 ? `${safeIndex + 1} / ${images.length}` : 'Ảnh tin nhắn'}
        </span>
        <button type="button" autoFocus className="chat-lightbox-close" aria-label="Đóng xem ảnh" onClick={(event) => { event.stopPropagation(); onClose() }}>×</button>
      </div>
      {images.length > 1 && (
        <button type="button" className="chat-lightbox-nav prev" aria-label="Ảnh trước" onClick={(event) => { event.stopPropagation(); setCurrentIndex((index) => (index - 1 + images.length) % images.length) }}>‹</button>
      )}
      <img src={activeImage.url} alt="Ảnh phóng to" className="chat-lightbox-image" onClick={(event) => event.stopPropagation()} />
      {images.length > 1 && (
        <button type="button" className="chat-lightbox-nav next" aria-label="Ảnh tiếp theo" onClick={(event) => { event.stopPropagation(); setCurrentIndex((index) => (index + 1) % images.length) }}>›</button>
      )}
    </div>,
    document.body,
  )
}

interface ResolvedAttachment {
  mediaId: string
  status: 'loading' | 'ready' | 'error'
  url?: string
  mediaType?: string
}

function MessageAttachments({ attachments, mine, hasText, onOpenLightbox }: {
  attachments: readonly { mediaId: string; sortOrder: number }[]
  mine: boolean
  hasText: boolean
  onOpenLightbox: (images: readonly LightboxImage[], index: number) => void
}) {
  const ordered = useMemo(() => [...attachments].sort((a, b) => a.sortOrder - b.sortOrder), [attachments])
  const [items, setItems] = useState<Record<string, ResolvedAttachment>>({})
  const [attempts, setAttempts] = useState<Record<string, number>>({})

  useEffect(() => {
    let alive = true
    for (const attachment of ordered) {
      const attempt = attempts[attachment.mediaId] ?? 0
      void attempt
      void messengerApi.mediaAccess(attachment.mediaId).then((result) => {
        if (!alive) return
        setItems((current) => ({ ...current, [attachment.mediaId]: { mediaId: attachment.mediaId, status: 'ready', url: result.url, mediaType: result.mediaType } }))
      }).catch(() => {
        if (!alive) return
        setItems((current) => ({ ...current, [attachment.mediaId]: { mediaId: attachment.mediaId, status: 'error' } }))
      })
    }
    return () => { alive = false }
  }, [ordered, attempts])

  const retryAttachment = (mediaId: string) => {
    setItems((current) => ({ ...current, [mediaId]: { mediaId, status: 'loading' } }))
    setAttempts((current) => ({ ...current, [mediaId]: (current[mediaId] ?? 0) + 1 }))
  }

  const resolvedList = ordered.map((attachment) => items[attachment.mediaId] ?? { mediaId: attachment.mediaId, status: 'loading' as const })
  const videoItems = resolvedList.filter((item) => item.status === 'ready' && item.mediaType === 'video')
  const nonVideoItems = resolvedList.filter((item) => !(item.status === 'ready' && item.mediaType === 'video'))
  const lightboxImages: LightboxImage[] = nonVideoItems
    .filter((item): item is ResolvedAttachment & { url: string } => item.status === 'ready' && Boolean(item.url))
    .map((item) => ({ mediaId: item.mediaId, url: item.url }))

  const isSingle = nonVideoItems.length === 1
  const gridClass = nonVideoItems.length === 2 || nonVideoItems.length === 4 ? 'cols-2' : 'cols-3'

  return <div className={`attachment-gallery ${mine ? 'mine' : ''} ${hasText ? 'with-text' : ''}`}>
    {nonVideoItems.length > 0 && (isSingle ? (() => {
      const item = nonVideoItems[0]
      if (item.status === 'error') {
        return <span className="attachment-loading" role="alert">Không thể tải tệp đính kèm. <button type="button" onClick={() => retryAttachment(item.mediaId)}>Thử lại</button></span>
      }
      if (item.status !== 'ready' || !item.url) {
        return <span className="attachment-skeleton single" role="status" aria-label="Đang tải media" />
      }
      return <button type="button" className="attachment-single-button" aria-label="Xem ảnh lớn" onClick={() => onOpenLightbox(lightboxImages, 0)}>
        <img src={item.url} alt="Tệp đính kèm" onError={() => setItems((current) => ({ ...current, [item.mediaId]: { mediaId: item.mediaId, status: 'error' } }))} />
      </button>
    })() : (
      <div className={`attachment-grid ${gridClass}`}>
        {nonVideoItems.map((item) => {
          if (item.status === 'error') {
            return <button key={item.mediaId} type="button" className="attachment-grid-error" onClick={() => retryAttachment(item.mediaId)}>Lỗi ảnh · Thử lại</button>
          }
          if (item.status !== 'ready' || !item.url) {
            return <span key={item.mediaId} className="attachment-skeleton tile" aria-label="Đang tải media" />
          }
          const imageIndex = lightboxImages.findIndex((image) => image.mediaId === item.mediaId)
          return <button key={item.mediaId} type="button" className="attachment-grid-item" aria-label="Xem ảnh lớn" onClick={() => onOpenLightbox(lightboxImages, Math.max(0, imageIndex))}>
            <img src={item.url} alt="Tệp đính kèm" onError={() => setItems((current) => ({ ...current, [item.mediaId]: { mediaId: item.mediaId, status: 'error' } }))} />
          </button>
        })}
      </div>
    ))}
    {videoItems.map((item) => <video key={item.mediaId} src={item.url} controls playsInline className="attachment-video" />)}
  </div>
}

function MessageBubble({ message, mine, ownReaction, avatar, deliveryStatus, seenReaders, onReply, onEdit, onDelete, onReact, onOpenLightbox }: {
  message: Message; mine: boolean; ownReaction?: string; avatar?: React.ReactNode; deliveryStatus?: 'sending' | 'sent' | 'seen'; seenReaders?: SeenReader[]; onReply: () => void; onEdit: () => void; onDelete: () => void; onReact: (type: string | null) => Promise<void>; onOpenLightbox: (images: readonly LightboxImage[], index: number) => void
}) {
  const [showActions, setShowActions] = useState(false)
  const [isUpdatingReaction, setIsUpdatingReaction] = useState(false)
  const actionsId = useId()
  const actionButtonRef = useRef<HTMLButtonElement>(null)
  const changeReaction = async (type: string | null) => {
    if (isUpdatingReaction) return
    setIsUpdatingReaction(true)
    try { await onReact(type) }
    finally { setIsUpdatingReaction(false) }
  }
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
  const deliveryLabel = deliveryStatus === 'sending' ? 'Đang gửi' : deliveryStatus === 'seen' ? 'Đã xem' : 'Đã gửi'
  const deliveryTitle = deliveryStatus === 'seen' && message.readAtUtc ? `Đã xem lúc ${messageFullTime(message.readAtUtc)}` : undefined
  return <article className={`message-row ${mine ? 'mine' : ''}`} data-message-id={message.id} title={messageFullTime(message.createdAtUtc)} onBlur={(event) => { if (!event.currentTarget.contains(event.relatedTarget)) setShowActions(false) }} onKeyDown={(event) => { if (event.key === 'Escape' && showActions) { event.stopPropagation(); setShowActions(false); actionButtonRef.current?.focus() } }}>
    {!mine && <span className="message-avatar">{avatar}</span>}
    <div className="message-stack">
      {message.replyTo && <div className="reply-preview">↪ {message.replyTo.isDeleted ? 'Tin nhắn đã gỡ' : message.replyTo.content ?? 'Media'}</div>}
      {message.story && <div className={`story-preview ${message.story.isAvailable ? '' : 'unavailable'}`}>
        <span>{message.story.isAvailable ? '◉' : '◌'}</span>
        <span><b>{message.story.isAvailable ? 'Story' : 'Story không khả dụng'}</b><small>{message.story.isAvailable ? message.story.caption ?? (message.story.mediaType === 'video' ? 'Video Story' : 'Ảnh Story') : 'Story này đã hết hạn hoặc bạn không còn quyền xem.'}</small></span>
      </div>}
      {message.deletedAtUtc ? (
        <div className="bubble deleted">Tin nhắn đã được gỡ</div>
      ) : (
        <>
          {message.content && <div className="bubble"><span>{message.content}</span></div>}
          {message.attachments?.length > 0 && (
            <MessageAttachments
              attachments={message.attachments}
              mine={mine}
              hasText={Boolean(message.content)}
              onOpenLightbox={onOpenLightbox}
            />
          )}
        </>
      )}
      {groupedReactions.length > 0 && <div className="reactions">{groupedReactions.map((item) => <button key={item.type} type="button" className={item.reactedByMe ? 'active' : ''} disabled={isUpdatingReaction} aria-label={`${item.label} (${item.count})`} title={item.reactedByMe ? `Bỏ ${item.label}` : item.label} onClick={() => void changeReaction(item.reactedByMe ? null : item.type)}><span>{item.emoji}</span>{item.count > 1 && <b>{item.count}</b>}</button>)}</div>}
      {seenReaders && seenReaders.length > 0 ? (
        <div className="seen-avatars" aria-label="Đã xem">
          {seenReaders.slice(0, 4).map((reader) => (
            <span key={reader.userId} className="seen-avatar" title={`${reader.name} đã xem${reader.readAtUtc ? ` lúc ${messageFullTime(reader.readAtUtc)}` : ''}`}>
              {reader.avatarUrl ? <img src={resolveApiUrl(reader.avatarUrl)} alt={reader.name} /> : reader.name.slice(0, 2).toUpperCase()}
            </span>
          ))}
          {seenReaders.length > 4 && <span className="seen-more">+{seenReaders.length - 4}</span>}
        </div>
      ) : (
        deliveryStatus && <small className={`delivery-status ${deliveryStatus}`} title={deliveryTitle}>{deliveryLabel}</small>
      )}
    </div>
    <time className="message-hover-time" dateTime={message.createdAtUtc} title={messageFullTime(message.createdAtUtc)}>{messageClock(message.createdAtUtc)}</time>
    {!message.deletedAtUtc && <div className="message-options"><button ref={actionButtonRef} type="button" className="message-options-toggle" aria-label="Tùy chọn tin nhắn" aria-expanded={showActions} aria-controls={actionsId} onClick={() => setShowActions((current) => !current)}>⋯</button>{showActions && <div id={actionsId} className="message-actions">
      <div className="reaction-bar" role="group" aria-label="Chọn cảm xúc">
        {reactionChoices.map((choice) => <button key={choice.type} type="button" className={ownReaction === choice.type ? 'active' : ''} disabled={isUpdatingReaction} title={ownReaction === choice.type ? `Bỏ ${choice.label}` : choice.label} aria-label={choice.label} aria-pressed={ownReaction === choice.type} onClick={() => { void changeReaction(ownReaction === choice.type ? null : choice.type); setShowActions(false) }}>{choice.emoji}</button>)}
      </div>
      <button type="button" title="Trả lời" aria-label="Trả lời tin nhắn" onClick={() => { onReply(); setShowActions(false) }}>↪</button>
      {mine && <><button type="button" title="Sửa" aria-label="Sửa tin nhắn" onClick={() => { onEdit(); setShowActions(false) }}>✎</button><button type="button" title="Gỡ" aria-label="Gỡ tin nhắn" onClick={() => { onDelete(); setShowActions(false) }}>×</button></>}
    </div>}</div>}
  </article>
}

function CreateConversation({ onClose, onDirect, onGroup }: { onClose: () => void; onDirect: (userId: string) => Promise<void>; onGroup: (title: string, ids: string[]) => Promise<void> }) {
  const [mode, setMode] = useState<'direct' | 'group'>('direct')
  const [search, setSearch] = useState('')
  const [users, setUsers] = useState<UserProfile[]>([])
  const [selected, setSelected] = useState<UserProfile[]>([])
  const [title, setTitle] = useState('')
  const [busy, setBusy] = useState(false)
  useEffect(() => {
    if (!search.trim()) { setUsers([]); return }
    const timeout = window.setTimeout(() => void searchApi.profiles(search).then((result) => setUsers(result.items)).catch(() => setUsers([])), 250)
    return () => window.clearTimeout(timeout)
  }, [search])
  const select = async (user: UserProfile) => {
    if (mode === 'direct') { setBusy(true); try { await onDirect(user.userId); onClose() } finally { setBusy(false) }; return }
    setSelected((current) => current.some((item) => item.userId === user.userId) ? current : [...current, user])
    setSearch('')
  }
  const create = async () => { if (!title.trim() || selected.length === 0) return; setBusy(true); try { await onGroup(title.trim(), selected.map((user) => user.userId)); onClose() } finally { setBusy(false) } }
  return <Modal title="Tạo cuộc trò chuyện" onClose={onClose}>
    <div className="tabs"><button className={mode === 'direct' ? 'active' : ''} onClick={() => setMode('direct')}>Tin nhắn mới</button><button className={mode === 'group' ? 'active' : ''} onClick={() => setMode('group')}>Nhóm mới</button></div>
    {mode === 'group' && <label>Tên nhóm<input value={title} onChange={(event) => setTitle(event.target.value)} maxLength={120} /></label>}
    <label>Tìm người dùng<input autoFocus value={search} onChange={(event) => setSearch(event.target.value)} placeholder="Tên hiển thị" /></label>
    {selected.length > 0 && <div className="selected-users">{selected.map((user) => <button key={user.userId} onClick={() => setSelected((current) => current.filter((item) => item.userId !== user.userId))}>{user.displayName} ×</button>)}</div>}
    <div className="search-results">{users.map((user) => <button key={user.userId} disabled={busy} onClick={() => void select(user)}><Avatar name={user.displayName} url={user.avatarUrl} /><span>{user.displayName}</span></button>)}</div>
    {mode === 'group' && <button className="primary" disabled={busy || !title.trim() || selected.length === 0} onClick={() => void create()}>Tạo nhóm ({selected.length + 1})</button>}
  </Modal>
}

function AddParticipantsDialog({ conversation, onClose, onAdd }: { conversation: Conversation; onClose: () => void; onAdd: (userIds: string[]) => Promise<void> }) {
  const [search, setSearch] = useState('')
  const [users, setUsers] = useState<UserProfile[]>([])
  const [selected, setSelected] = useState<UserProfile[]>([])
  const [busy, setBusy] = useState(false)
  const existingUserIds = new Set(conversation.participants.map((participant) => participant.userId))
  useEffect(() => {
    if (!search.trim()) { setUsers([]); return }
    const timeout = window.setTimeout(() => void searchApi.profiles(search).then((result) => setUsers(result.items.filter((user) => !existingUserIds.has(user.userId)))).catch(() => setUsers([])), 250)
    return () => window.clearTimeout(timeout)
  }, [search, conversation.id])
  const add = async () => {
    if (selected.length === 0) return
    setBusy(true)
    try { await onAdd(selected.map((user) => user.userId)); onClose() } finally { setBusy(false) }
  }
  return <Modal title="Thêm thành viên" onClose={onClose}>
    <label>Tìm người dùng<input autoFocus value={search} onChange={(event) => setSearch(event.target.value)} placeholder="Tên hiển thị" /></label>
    {selected.length > 0 && <div className="selected-users">{selected.map((user) => <button type="button" key={user.userId} onClick={() => setSelected((current) => current.filter((item) => item.userId !== user.userId))}>{user.displayName} ×</button>)}</div>}
    <div className="search-results">{users.map((user) => <button type="button" key={user.userId} disabled={busy} onClick={() => { setSelected((current) => current.some((item) => item.userId === user.userId) ? current : [...current, user]); setSearch('') }}><Avatar name={user.displayName} url={user.avatarUrl} /><span>{user.displayName}</span></button>)}</div>
    <button type="button" className="primary" disabled={busy || selected.length === 0} onClick={() => void add()}>Thêm {selected.length || ''} thành viên</button>
  </Modal>
}

function RenameGroupDialog({ currentTitle, onClose, onSave }: { currentTitle: string; onClose: () => void; onSave: (title: string) => Promise<void> }) {
  const [title, setTitle] = useState(currentTitle)
  const [busy, setBusy] = useState(false)
  const save = async () => { if (!title.trim()) return; setBusy(true); try { await onSave(title.trim()); onClose() } finally { setBusy(false) } }
  return <Modal title="Đổi tên nhóm" onClose={onClose}><label>Tên nhóm<input autoFocus value={title} maxLength={120} onChange={(event) => setTitle(event.target.value)} /></label><button type="button" className="primary" disabled={busy || !title.trim()} onClick={() => void save()}>Lưu</button></Modal>
}

function EditMessageDialog({ message, onClose, onSave }: { message: Message; onClose: () => void; onSave: (content: string) => Promise<void> }) {
  const [content, setContent] = useState(message.content ?? '')
  const [busy, setBusy] = useState(false)
  const save = async () => { if (!content.trim()) return; setBusy(true); try { await onSave(content.trim()); onClose() } finally { setBusy(false) } }
  return <Modal title="Chỉnh sửa tin nhắn" onClose={onClose}><label>Nội dung<textarea autoFocus value={content} rows={4} onChange={(event) => setContent(event.target.value)} /></label><button type="button" className="primary" disabled={busy || !content.trim()} onClick={() => void save()}>Lưu</button></Modal>
}

function SearchConversationDialog({ conversationId, onClose, onSelect }: { conversationId: string; onClose: () => void; onSelect: (message: Message) => void }) {
  const [query, setQuery] = useState('')
  const [results, setResults] = useState<Message[]>([])
  const [loading, setLoading] = useState(false)
  const [error, setError] = useState<string | null>(null)
  useEffect(() => {
    const value = query.trim()
    if (!value) { setResults([]); setError(null); return }
    let current = true
    const timer = window.setTimeout(() => {
      setLoading(true)
      void messengerApi.searchMessages(conversationId, value).then((items) => {
        if (current) { setResults(items); setError(null) }
      }).catch((reason) => {
        if (current) setError(reason instanceof ApiError ? reason.message : 'Không thể tìm tin nhắn.')
      }).finally(() => { if (current) setLoading(false) })
    }, 220)
    return () => { current = false; window.clearTimeout(timer) }
  }, [conversationId, query])

  return <Modal title="Tìm trong đoạn chat" onClose={onClose}>
    <label>Từ khóa<input autoFocus value={query} onChange={(event) => setQuery(event.target.value)} placeholder="Nhập nội dung cần tìm" maxLength={200} /></label>
    {loading && <p className="modal-description">Đang tìm…</p>}
    {error && <p className="alert">{error}</p>}
    {query.trim() && !loading && !error && <div className="message-search-results">{results.length ? results.map((message) => <button type="button" key={message.id} onClick={() => { onSelect(message); onClose() }}><span>{message.content}</span><time dateTime={message.createdAtUtc}>{messageFullTime(message.createdAtUtc)}</time></button>) : <p>Không tìm thấy tin nhắn phù hợp.</p>}</div>}
  </Modal>
}

function ConfirmDialog({ title, description, confirmLabel, onClose, onConfirm }: { title: string; description: string; confirmLabel: string; onClose: () => void; onConfirm: () => Promise<void> }) {
  const [busy, setBusy] = useState(false)
  const confirm = async () => { setBusy(true); try { await onConfirm(); onClose() } finally { setBusy(false) } }
  return <Modal title={title} onClose={onClose}><p className="modal-description">{description}</p><div className="modal-actions"><button type="button" className="secondary" disabled={busy} onClick={onClose}>Hủy</button><button type="button" className="danger" disabled={busy} onClick={() => void confirm()}>{confirmLabel}</button></div></Modal>
}

function Avatar({ name, url }: { name: string; url?: string | null }) {
  return url ? <img className="avatar" src={resolveApiUrl(url)} alt="" /> : <span className="avatar">{name.slice(0, 2).toUpperCase()}</span>
}

function ConversationAvatar({ conversation, profiles, isOnline }: { conversation: Conversation; profiles?: ReadonlyMap<string, UserProfile>; isOnline?: boolean }) {
  const [url, setUrl] = useState<string | null>(null)
  useEffect(() => {
    if (!conversation.photoMediaId) { setUrl(null); return }
    let isCurrent = true
    void messengerApi.mediaUrl(conversation.photoMediaId).then((value) => {
      if (isCurrent) setUrl(value)
    }).catch(() => { if (isCurrent) setUrl(null) })
    return () => { isCurrent = false }
  }, [conversation.photoMediaId])
  const directProfile = conversation.participantUserId ? profiles?.get(conversation.participantUserId) : null
  const avatar = <Avatar name={displayConversation(conversation, profiles)} url={url ?? directProfile?.avatarUrl} />
  if (isOnline === undefined || conversation.type === 'group' || !conversation.participantUserId) return avatar
  return <span className="avatar-presence">{avatar}<span className={`presence ${isOnline ? 'online' : ''}`} aria-label={isOnline ? 'Đang hoạt động' : 'Ngoại tuyến'} title={isOnline ? 'Đang hoạt động' : 'Ngoại tuyến'} /></span>
}

interface ConversationSearchResult {
  term: string
  items: Conversation[]
  nextOffset: number | null
  pending: boolean
  error: string | null
}

function nextPageOffset(page: PagedResponse<unknown>) {
  const end = page.offset + page.items.length
  return page.items.length > 0 && end < page.total ? end : null
}

function AppShell({ session, onSignOut }: { session: AuthSession; onSignOut: () => Promise<void> }) {
  // Refresh calendar labels when the tab stays open across midnight.
  const [, refreshTimeLabels] = useState(0)
  useEffect(() => {
    const timer = window.setInterval(() => refreshTimeLabels((value) => value + 1), 60_000)
    return () => window.clearInterval(timer)
  }, [])
  const [conversations, setConversations] = useState<Conversation[]>([])
  const [archivedConversations, setArchivedConversations] = useState<Conversation[]>([])
  const [nextConversationOffset, setNextConversationOffset] = useState<number | null>(null)
  const [conversationQuery, setConversationQuery] = useState('')
  const [searchResult, setSearchResult] = useState<ConversationSearchResult | null>(null)
  const [searchRevision, setSearchRevision] = useState(0)
  const searchRequestRef = useRef<AbortController | null>(null)
  const [activeId, setActiveId] = useState<string | null>(null)
  const [selectedConversation, setSelectedConversation] = useState<Conversation | null>(null)
  const [messages, setMessages] = useState<Message[]>([])
  const [drafts, setDrafts] = useState<ReadonlyMap<string, ConversationDraft>>(new Map())
  const [sendingConversationIds, setSendingConversationIds] = useState<ReadonlySet<string>>(new Set())
  const sendingConversationsRef = useRef(new Set<string>())
  const [isLoadingMessages, setIsLoadingMessages] = useState(false)
  const [isLoadingMoreMessages, setIsLoadingMoreMessages] = useState(false)
  const [messagesError, setMessagesError] = useState<string | null>(null)
  const [readError, setReadError] = useState<string | null>(null)
  const [hasNewMessages, setHasNewMessages] = useState(false)
  const [connectionStatus, setConnectionStatus] = useState<'connecting' | 'connected' | 'reconnecting' | 'disconnected'>('connecting')
  const [nextMessageOffset, setNextMessageOffset] = useState<number | null>(null)
  const [sendingMessageIds, setSendingMessageIds] = useState<ReadonlySet<string>>(new Set())
  const [replyTo, setReplyTo] = useState<Message | null>(null)
  const [typingUserIds, setTypingUserIds] = useState<string[]>([])
  const [lightbox, setLightbox] = useState<{ images: readonly LightboxImage[]; index: number } | null>(null)
  const [onlineIds, setOnlineIds] = useState<ReadonlySet<string>>(new Set())
  const [profiles, setProfiles] = useState<ReadonlyMap<string, UserProfile>>(new Map())
  const [error, setError] = useState<string | null>(null)
  const [showCreate, setShowCreate] = useState(false)
  const [showAddParticipants, setShowAddParticipants] = useState(false)
  const [showRenameGroup, setShowRenameGroup] = useState(false)
  const [showMessageSearch, setShowMessageSearch] = useState(false)
  const [editingMessage, setEditingMessage] = useState<Message | null>(null)
  const [confirmation, setConfirmation] = useState<{ title: string; description: string; confirmLabel: string; onConfirm: () => Promise<void> } | null>(null)
  const connectionRef = useRef<ReturnType<HubConnectionBuilder['build']> | null>(null)
  const typingTimeout = useRef<number | null>(null)
  const remoteTypingTimeoutsRef = useRef<Map<string, number>>(new Map())
  const groupPhotoInputRef = useRef<HTMLInputElement>(null)
  const activeIdRef = useRef(activeId)
  const messageListRef = useRef<HTMLDivElement>(null)
  const messagesRef = useRef(messages)
  const messageSessionRef = useRef(0)
  const messagesPendingRef = useRef(false)
  const historyLoadedRef = useRef(false)
  const conversationListLoadedRef = useRef(false)
  const autoScrollRef = useRef(true)
  const prependScrollRef = useRef<{ top: number; height: number } | null>(null)
  const pendingReadRef = useRef(new Set<string>())
  const readThroughRef = useRef(new Map<string, { id: string; createdAtUtc: string }>())
  useLayoutEffect(() => { activeIdRef.current = activeId; messagesRef.current = messages }, [activeId, messages])
  const searchTerm = conversationQuery.trim()
  const currentSearch = searchTerm && searchResult?.term === searchTerm ? searchResult : null
  const searching = searchTerm !== ''
  const searchPending = searching && (!currentSearch || currentSearch.pending)
  const matchingConversations = currentSearch?.items
  const visibleConversations = searching ? matchingConversations?.filter((item) => !item.isArchived) ?? [] : conversations
  const visibleArchivedConversations = searching ? matchingConversations?.filter((item) => item.isArchived) ?? [] : archivedConversations
  const visibleNextOffset = searching ? currentSearch?.nextOffset ?? null : nextConversationOffset
  const allConversations = useMemo(() => [...conversations, ...archivedConversations, ...(matchingConversations ?? []), ...(selectedConversation ? [selectedConversation] : [])], [archivedConversations, conversations, matchingConversations, selectedConversation])
  const active = allConversations.find((conversation) => conversation.id === activeId) ?? null
  const currentUserProfile = profiles.get(session.user.id)

  useEffect(() => {
    let isCurrent = true
    void messengerApi.currentUser().then((profile) => {
      if (isCurrent) setProfiles((current) => new Map(current).set(profile.userId, profile))
    }).catch(() => undefined)
    return () => { isCurrent = false }
  }, [])

  const loadConversations = useCallback(async (offset = 0) => {
    const page = await messengerApi.conversations({ offset })
    setConversations((current) => offset > 0 ? [...current, ...page.items.filter((item) => !current.some((existing) => existing.id === item.id))] : page.items)
    setNextConversationOffset(nextPageOffset(page))
    if (offset === 0 && !conversationListLoadedRef.current) {
      conversationListLoadedRef.current = true
      setActiveId((current) => current ?? page.items[0]?.id ?? null)
    }
  }, [])
  const loadArchivedConversations = useCallback(async () => {
    const page = await messengerApi.conversations({ includeArchived: true })
    setArchivedConversations(page.items.filter((item) => item.isArchived))
  }, [])
  const loadConversationSearch = useCallback(async (term: string, offset = 0) => {
    searchRequestRef.current?.abort()
    const request = new AbortController()
    searchRequestRef.current = request
    setSearchResult((current) => current?.term === term
      ? { ...current, pending: true, error: null }
      : { term, items: [], nextOffset: null, pending: true, error: null })

    try {
      const page = await messengerApi.conversations({ offset, includeArchived: true, search: term, signal: request.signal })
      if (request.signal.aborted) return
      setSearchResult((current) => {
        if (current?.term !== term) return current
        const items = offset > 0 ? [...current.items, ...page.items.filter((item) => !current.items.some((existing) => existing.id === item.id))] : page.items
        return { term, items, nextOffset: nextPageOffset(page), pending: false, error: null }
      })
    } catch (reason) {
      if (request.signal.aborted) return
      const error = reason instanceof ApiError ? reason.message : 'Không thể tìm cuộc trò chuyện.'
      setSearchResult((current) => current?.term === term ? { ...current, pending: false, error } : current)
    }
  }, [])
  const refreshConversationSearch = useCallback(() => setSearchRevision((current) => current + 1), [])
  useEffect(() => {
    if (!searchTerm) return
    const timer = window.setTimeout(() => void loadConversationSearch(searchTerm), 250)
    return () => {
      window.clearTimeout(timer)
      searchRequestRef.current?.abort()
    }
  }, [searchTerm, searchRevision, loadConversationSearch])
  const loadMessages = useCallback(async (conversationId: string, offset = 0) => {
    if (activeIdRef.current !== conversationId || messagesPendingRef.current) return
    const generation = messageSessionRef.current
    messagesPendingRef.current = true
    setMessagesError(null)
    if (offset > 0) setIsLoadingMoreMessages(true)
    else setIsLoadingMessages(!historyLoadedRef.current)
    try {
      const page = await messengerApi.messages(conversationId, offset)
      if (generation !== messageSessionRef.current || activeIdRef.current !== conversationId) return
      if (offset > 0 && messageListRef.current) prependScrollRef.current = { top: messageListRef.current.scrollTop, height: messageListRef.current.scrollHeight }
      setMessages((current) => page.items.reduce(upsertMessage, current))
      if (offset > 0 || !historyLoadedRef.current) {
        setNextMessageOffset(nextPageOffset(page))
      }
      historyLoadedRef.current = true
    } catch (reason) {
      if (generation === messageSessionRef.current && activeIdRef.current === conversationId) setMessagesError(reason instanceof ApiError ? reason.message : 'Không thể tải tin nhắn.')
    } finally {
      if (generation === messageSessionRef.current) {
        messagesPendingRef.current = false
        setIsLoadingMessages(false)
        setIsLoadingMoreMessages(false)
      }
    }
  }, [])
  const refreshConversationLists = useCallback(async () => {
    await Promise.all([loadConversations(), loadArchivedConversations()])
  }, [loadArchivedConversations, loadConversations])
  const removeConversation = useCallback((conversationId: string) => {
    const remove = (items: Conversation[]) => items.filter((item) => item.id !== conversationId)
    setConversations(remove)
    setArchivedConversations(remove)
    setSearchResult((current) => current && { ...current, items: remove(current.items) })
    setSelectedConversation((current) => current?.id === conversationId ? null : current)
    setActiveId((current) => current === conversationId ? null : current)
  }, [])
  useEffect(() => { void refreshConversationLists().catch((reason) => setError(reason instanceof ApiError ? reason.message : 'Không thể tải cuộc trò chuyện.')) }, [refreshConversationLists])
  useEffect(() => {
    const unknownIds = [...new Set(allConversations.flatMap((conversation) => conversation.type === 'direct' && conversation.participantUserId ? [conversation.participantUserId] : conversation.participants.map((participant) => participant.userId)).filter((userId) => !profiles.has(userId)))]
    if (unknownIds.length === 0) return
    let isCurrent = true
    void Promise.all(unknownIds.map((userId) => messengerApi.user(userId).catch(() => null))).then((users) => {
      if (!isCurrent) return
      const resolvedProfiles = users.filter((user): user is UserProfile => user !== null)
      if (resolvedProfiles.length === 0) return
      setProfiles((current) => {
        const next = new Map(current)
        resolvedProfiles.forEach((profile) => next.set(profile.userId, profile))
        return next
      })
    })
    return () => { isCurrent = false }
  }, [allConversations, profiles])
  useLayoutEffect(() => {
    messageSessionRef.current += 1
    messagesPendingRef.current = false
    historyLoadedRef.current = false
    autoScrollRef.current = true
    prependScrollRef.current = null
    setMessages([])
    setNextMessageOffset(null)
    setIsLoadingMessages(Boolean(activeId))
    setIsLoadingMoreMessages(false)
    setMessagesError(null)
    setReadError(null)
    setHasNewMessages(false)
    setReplyTo(null)
    for (const timeoutId of remoteTypingTimeoutsRef.current.values()) window.clearTimeout(timeoutId)
    remoteTypingTimeoutsRef.current.clear()
    setTypingUserIds([])
    return () => { messageSessionRef.current += 1 }
  }, [activeId])
  useEffect(() => { if (activeId) void loadMessages(activeId) }, [activeId, loadMessages])

  const readVisibleMessages = useCallback(function checkVisibleMessages(): void {
    const conversationId = activeIdRef.current
    const viewport = messageListRef.current
    if (!conversationId || !viewport || document.visibilityState !== 'visible' || pendingReadRef.current.has(conversationId)) return
    const bounds = viewport.getBoundingClientRect()
    const rows = [...viewport.querySelectorAll<HTMLElement>('[data-message-id]')]
    const latestVisible = [...messagesRef.current].reverse().find((message) => {
      if (message.conversationId !== conversationId || message.senderUserId === session.user.id) return false
      const lastRead = readThroughRef.current.get(conversationId)
      if (lastRead && (Date.parse(message.createdAtUtc) < Date.parse(lastRead.createdAtUtc) || (message.createdAtUtc === lastRead.createdAtUtc && message.id.localeCompare(lastRead.id) <= 0))) return false
      const row = rows.find((element) => element.dataset.messageId === message.id)
      if (!row) return false
      const rect = row.getBoundingClientRect()
      return rect.height > 0 && Math.min(rect.bottom, bounds.bottom, window.innerHeight) - Math.max(rect.top, bounds.top, 0) >= Math.min(rect.height, bounds.height) * 0.5
    })
    if (!latestVisible) return
    pendingReadRef.current.add(conversationId)
    let succeeded = false
    void messengerApi.read(conversationId, latestVisible.id).then(() => {
      succeeded = true
      readThroughRef.current.set(conversationId, { id: latestVisible.id, createdAtUtc: latestVisible.createdAtUtc })
      if (activeIdRef.current === conversationId) setReadError(null)
      void refreshConversationLists().catch(() => undefined)
    }).catch(() => {
      if (activeIdRef.current === conversationId) setReadError('Chưa thể cập nhật trạng thái đã đọc.')
    }).finally(() => {
      pendingReadRef.current.delete(conversationId)
      if (succeeded && activeIdRef.current === conversationId) window.requestAnimationFrame(checkVisibleMessages)
    })
  }, [refreshConversationLists, session.user.id])
  useLayoutEffect(() => {
    const viewport = messageListRef.current
    if (!viewport) return
    const previous = prependScrollRef.current
    if (previous) {
      viewport.scrollTop = previous.top + viewport.scrollHeight - previous.height
      prependScrollRef.current = null
    } else if (autoScrollRef.current) viewport.scrollTop = viewport.scrollHeight
    readVisibleMessages()
  }, [messages, typingUserIds.length, readVisibleMessages])
  useEffect(() => {
    document.addEventListener('visibilitychange', readVisibleMessages)
    return () => document.removeEventListener('visibilitychange', readVisibleMessages)
  }, [readVisibleMessages])
  useEffect(() => {
    let isCurrent = true
    const remoteTypingTimeouts = remoteTypingTimeoutsRef.current
    const setRemoteTyping = (userId: string, isTyping: boolean) => {
      if (userId === session.user.id) return
      const previous = remoteTypingTimeouts.get(userId)
      if (previous) {
        window.clearTimeout(previous)
        remoteTypingTimeouts.delete(userId)
      }
      if (!isTyping) {
        setTypingUserIds((current) => current.includes(userId) ? current.filter((id) => id !== userId) : current)
        return
      }
      setTypingUserIds((current) => current.includes(userId) ? current : [...current, userId])
      const timeoutId = window.setTimeout(() => {
        remoteTypingTimeouts.delete(userId)
        if (isCurrent) setTypingUserIds((current) => current.filter((id) => id !== userId))
      }, 3_000)
      remoteTypingTimeouts.set(userId, timeoutId)
    }
    const connection = new HubConnectionBuilder().withUrl(`${apiBaseUrl}/hubs/messages`, { accessTokenFactory: () => getSession()?.accessToken ?? '' }).withAutomaticReconnect().configureLogging(import.meta.env.DEV ? LogLevel.Warning : LogLevel.Error).build()
    connectionRef.current = connection
    connection.on('MessageCreated', (message: Message) => { if (message.conversationId === activeIdRef.current) { setRemoteTyping(message.senderUserId, false); if (!autoScrollRef.current) setHasNewMessages(true); setMessages((current) => upsertMessage(current, message)) }; void refreshConversationLists().catch(() => undefined) })
    connection.on('MessageEdited', (message: Message) => { if (message.conversationId === activeIdRef.current) setMessages((current) => upsertMessage(current, message)) })
    connection.on('MessageDeleted', (event: { messageId: string; conversationId: string; deletedAtUtc: string }) => { if (event.conversationId === activeIdRef.current) setMessages((current) => current.map((message) => message.id === event.messageId ? { ...message, content: null, attachments: [], reactions: [], deletedAtUtc: event.deletedAtUtc } : message)) })
    connection.on('MessagesRead', (event: { conversationId: string; readerUserId: string; lastReadMessageId: string; readAtUtc: string }) => {
      if (event.conversationId !== activeIdRef.current || event.readerUserId === session.user.id) return
      setMessages((current) => {
        const lastReadIndex = current.findIndex((message) => message.id === event.lastReadMessageId)
        return lastReadIndex < 0 ? current : current.map((message, index) => message.senderUserId === session.user.id && index <= lastReadIndex && !message.readAtUtc ? { ...message, readAtUtc: event.readAtUtc } : message)
      })
    })
    connection.on('MessageReactionChanged', () => { if (activeIdRef.current) void loadMessages(activeIdRef.current) })
    const refreshConversations = () => {
      refreshConversationSearch()
      void refreshConversationLists().catch(() => undefined)
    }
    connection.on('ConversationCreated', refreshConversations)
    connection.on('ConversationUpdated', refreshConversations)
    connection.on('ParticipantRemoved', (event: { conversationId: string; userId: string }) => {
      if (event.userId === session.user.id) removeConversation(event.conversationId)
      refreshConversations()
    })
    connection.on('TypingStarted', (event: { conversationId: string; senderUserId: string }) => { if (event.conversationId === activeIdRef.current) setRemoteTyping(event.senderUserId, true) })
    connection.on('TypingChanged', (event: { conversationId: string; senderUserId: string; isTyping: boolean }) => { if (event.conversationId === activeIdRef.current) setRemoteTyping(event.senderUserId, event.isTyping) })
    connection.on('PresenceSnapshot', (snapshot: { userIds: string[] }) => setOnlineIds(new Set(snapshot.userIds)))
    connection.on('PresenceChanged', (event: { userId: string; isOnline: boolean }) => setOnlineIds((current) => {
      const next = new Set(current)
      if (event.isOnline) next.add(event.userId)
      else next.delete(event.userId)
      return next
    }))
    connection.onreconnecting(() => { if (isCurrent) { setConnectionStatus('reconnecting'); setOnlineIds(new Set()) } })
    connection.onclose(() => { if (isCurrent) { setConnectionStatus('disconnected'); setOnlineIds(new Set()) } })
    connection.onreconnected(() => { if (!isCurrent) return; setConnectionStatus('connected'); refreshConversations(); if (activeIdRef.current) void loadMessages(activeIdRef.current) })
    void connection.start().then(() => { if (isCurrent) setConnectionStatus('connected') }).catch(() => { if (isCurrent) setConnectionStatus('disconnected') })
    return () => {
      isCurrent = false
      for (const timeoutId of remoteTypingTimeouts.values()) window.clearTimeout(timeoutId)
      remoteTypingTimeouts.clear()
      void connection.stop().catch(() => undefined)
      if (connectionRef.current === connection) connectionRef.current = null
    }
  }, [loadMessages, refreshConversationLists, refreshConversationSearch, removeConversation, session.user.id])

  const reconnect = async () => {
    const connection = connectionRef.current
    if (connection?.state !== HubConnectionState.Disconnected) return
    setConnectionStatus('connecting')
    try {
      await connection.start()
    } catch { setConnectionStatus('disconnected'); return }
    if (connectionRef.current !== connection) return
    setConnectionStatus('connected')
    void refreshConversationLists().catch((reason) => setError(reason instanceof ApiError ? reason.message : 'Không thể tải cuộc trò chuyện.'))
    if (activeIdRef.current) await loadMessages(activeIdRef.current)
  }

  const send = async (content: string, files: File[]) => {
    if (!activeId) return
    const conversationId = activeId
    if (sendingConversationsRef.current.has(conversationId)) throw new ApiError('Tin nhắn đang được gửi.', 0)
    sendingConversationsRef.current.add(conversationId)
    setSendingConversationIds((current) => new Set(current).add(conversationId))
    const sentDraft = drafts.get(conversationId)
    const replyToMessageId = replyTo?.id
    const pendingId = `pending-${crypto.randomUUID()}`
    const pendingMessage: Message = {
      id: pendingId, conversationId, senderUserId: session.user.id, content: content || (files.length ? 'Đang tải tệp đính kèm…' : null), createdAtUtc: new Date().toISOString(), readAtUtc: null,
      type: files.length ? 'media' : 'text', replyToMessageId: replyTo?.id ?? null, replyTo: replyTo ? { id: replyTo.id, senderUserId: replyTo.senderUserId, content: replyTo.content, type: replyTo.type, isDeleted: replyTo.deletedAtUtc !== null } : null,
      editedAtUtc: null, deletedAtUtc: null, attachments: [], reactions: [], story: null,
    }
    setMessages((current) => upsertMessage(current, pendingMessage))
    autoScrollRef.current = true
    setSendingMessageIds((current) => new Set(current).add(pendingId))
    try {
      const mediaIds = await Promise.all(files.map((file) => messengerApi.upload(file)))
      const message = await messengerApi.send(conversationId, content, mediaIds, replyToMessageId)
      if (activeIdRef.current === conversationId) {
        setMessages((current) => upsertMessage(current.filter((item) => item.id !== pendingId), message))
        setReplyTo(null)
      }
      setDrafts((current) => { if (current.get(conversationId) !== sentDraft) return current; const next = new Map(current); next.delete(conversationId); return next })
      void refreshConversationLists().catch(() => undefined)
    } catch (reason) {
      if (activeIdRef.current === conversationId) setMessages((current) => current.filter((item) => item.id !== pendingId))
      throw reason
    } finally {
      setSendingMessageIds((current) => { const next = new Set(current); next.delete(pendingId); return next })
      sendingConversationsRef.current.delete(conversationId)
      setSendingConversationIds((current) => { const next = new Set(current); next.delete(conversationId); return next })
    }
  }
  const sendTyping = () => { const connection = connectionRef.current; if (connection?.state === HubConnectionState.Connected && activeId) void connection.invoke('Typing', activeId).catch(() => undefined); if (typingTimeout.current) window.clearTimeout(typingTimeout.current); typingTimeout.current = window.setTimeout(() => { typingTimeout.current = null }, 800) }
  const openConversation = (conversation: Conversation) => {
    setSelectedConversation(conversation)
    setActiveId(conversation.id)
  }
  const showCreatedConversation = async (conversation: Conversation) => {
    refreshConversationSearch()
    await refreshConversationLists()
    openConversation(conversation)
  }
  const createDirect = async (userId: string) => showCreatedConversation(await messengerApi.direct(userId))
  const createGroup = async (title: string, userIds: string[]) => showCreatedConversation(await messengerApi.group(title, userIds))
  const applyConversationUpdate = (updated: Conversation) => {
    const update = (items: Conversation[]) => items.map((item) => item.id === updated.id ? updated : item)
    setConversations(update)
    setArchivedConversations(update)
    setSearchResult((current) => current && { ...current, items: update(current.items) })
    setSelectedConversation((current) => current?.id === updated.id ? updated : current)
  }
  const setConversationArchived = async (conversation: Conversation, archived: boolean) => {
    applyConversationUpdate(await messengerApi.updateConversation(conversation.id, { archived }))
    refreshConversationSearch()
    await refreshConversationLists()
  }
  const muteConversation = async (conversation: Conversation) => {
    applyConversationUpdate(await messengerApi.updateConversation(conversation.id, { mutedUntilUtc: new Date(Date.now() + 8 * 60 * 60 * 1000).toISOString() }))
    await refreshConversationLists()
  }
  const updateGroupTitle = async (title: string) => {
    if (!active || active.type !== 'group') return
    applyConversationUpdate(await messengerApi.updateConversation(active.id, { title }))
    refreshConversationSearch()
  }
  const updateGroupPhoto = async (file: File) => {
    if (!active || active.type !== 'group') return
    const photoMediaId = await messengerApi.upload(file)
    applyConversationUpdate(await messengerApi.updateConversation(active.id, { photoMediaId }))
  }
  const leave = async () => {
    if (!active) return
    await messengerApi.leave(active.id)
    removeConversation(active.id)
    refreshConversationSearch()
  }
  const addParticipants = async (userIds: string[]) => { if (!active || userIds.length === 0) return; applyConversationUpdate(await messengerApi.addParticipants(active.id, userIds)) }
  const editMessage = async (message: Message, content: string) => { const updated = await messengerApi.edit(message.id, content); setMessages((current) => upsertMessage(current, updated)) }
  const deleteMessage = async (message: Message) => { await messengerApi.unsend(message.id); setMessages((current) => current.map((item) => item.id === message.id ? { ...item, content: null, attachments: [], reactions: [], deletedAtUtc: new Date().toISOString() } : item)) }
  const updateMessageReaction = async (message: Message, type: string | null) => {
    try {
      setError(null)
      const reaction = type ? await messengerApi.react(message.id, type) : await messengerApi.removeReaction(message.id)
      setMessages((current) => current.map((item) => {
        if (item.id !== message.id || item.deletedAtUtc) return item
        const remaining = (item.reactions ?? []).filter((existing) => existing.userId !== session.user.id)
        return { ...item, reactions: reaction ? [...remaining, reaction] : remaining }
      }))
    } catch (reason) {
      setError(reason instanceof ApiError ? reason.message : 'Không thể cập nhật cảm xúc.')
    }
  }
  const manageParticipant = async (participant: Participant, action: 'remove' | 'admin' | 'member' | 'owner') => {
    if (!active) return
    if (action === 'remove') await messengerApi.removeParticipant(active.id, participant.userId)
    if (action === 'admin' || action === 'member') await messengerApi.changeRole(active.id, participant.userId, action)
    if (action === 'owner') await messengerApi.transferOwnership(active.id, participant.userId)
    const updated = await messengerApi.conversation(active.id)
    applyConversationUpdate(updated)
  }
  const myParticipant = active?.participants.find((participant) => participant.userId === session.user.id)
  const activeProfileUrl = active?.participantUserId ? `${import.meta.env.VITE_WEB_URL ?? 'http://localhost:5173'}/profile/${active.participantUserId}` : null
  const latestOwnMessageId = [...messages].reverse().find((message) => message.senderUserId === session.user.id && message.deletedAtUtc === null)?.id
  const deliveryStatus = (message: Message) => message.id !== latestOwnMessageId ? undefined : sendingMessageIds.has(message.id) ? 'sending' : message.readAtUtc ? 'seen' : 'sent'

  return <main className="zola-light-shell">
    <aside className="conversation-pane">
      <header className="pane-header">
        <a className="pane-brand" href={import.meta.env.VITE_WEB_URL ?? 'http://localhost:5173'} title="Về Fookbase">
          <img ref={attachBrandIconHover} className="zola-brand-mark" draggable={false} src={`${import.meta.env.BASE_URL}logo-head.svg`} alt="Về Fookbase" />
        </a>
        <div className="current-user"><Avatar name={currentUserProfile?.displayName ?? 'Tài khoản của bạn'} url={currentUserProfile?.avatarUrl} /><div><strong>{currentUserProfile?.displayName ?? 'Tài khoản của bạn'}</strong></div></div>
        <button className="icon-button" title="Tin nhắn mới" onClick={() => setShowCreate(true)}>✎</button>
      </header>
      <input type="search" className="conversation-filter" aria-label="Tìm cuộc trò chuyện" placeholder="Tìm cuộc trò chuyện" maxLength={120} value={conversationQuery} onChange={(event) => setConversationQuery(event.target.value)} />
      <div className="conversation-list" aria-busy={searchPending}>{visibleConversations.map((conversation) => <button key={conversation.id} className={`conversation-item ${conversation.id === activeId ? 'selected' : ''}`} onClick={() => openConversation(conversation)}>
        <ConversationAvatar conversation={conversation} profiles={profiles} isOnline={Boolean(conversation.participantUserId && onlineIds.has(conversation.participantUserId))} /><span><b>{displayConversation(conversation, profiles)}</b><small>{messageSummary(conversation.lastMessage)}</small>{conversation.lastMessage && <time className="conversation-time" dateTime={conversation.lastMessage.createdAtUtc} title={messageFullTime(conversation.lastMessage.createdAtUtc)} aria-label={messageFullTime(conversation.lastMessage.createdAtUtc)}>{conversationTime(conversation.lastMessage.createdAtUtc)}</time>}</span>{conversation.unreadCount > 0 && <em>{conversation.unreadCount > 99 ? '99+' : conversation.unreadCount}</em>}</button>)}
        {visibleArchivedConversations.length > 0 && <section className="archived-conversations"><h2>Cuộc trò chuyện đã lưu trữ <span>{visibleArchivedConversations.length}</span></h2>{visibleArchivedConversations.map((conversation) => <div key={conversation.id} className={`archived-conversation ${conversation.id === activeId ? 'selected' : ''}`}>
          <button className="conversation-item" onClick={() => openConversation(conversation)}><ConversationAvatar conversation={conversation} profiles={profiles} isOnline={Boolean(conversation.participantUserId && onlineIds.has(conversation.participantUserId))} /><span><b>{displayConversation(conversation, profiles)}</b><small>{messageSummary(conversation.lastMessage)}</small>{conversation.lastMessage && <time className="conversation-time" dateTime={conversation.lastMessage.createdAtUtc} title={messageFullTime(conversation.lastMessage.createdAtUtc)} aria-label={messageFullTime(conversation.lastMessage.createdAtUtc)}>{conversationTime(conversation.lastMessage.createdAtUtc)}</time>}</span></button>
          <button className="unarchive-button" type="button" onClick={() => void setConversationArchived(conversation, false).catch((reason) => setError(reason instanceof ApiError ? reason.message : 'Không thể bỏ lưu trữ cuộc trò chuyện.'))}>Bỏ lưu trữ</button>
        </div>)}</section>}
        {searchPending && !matchingConversations?.length && <p className="empty-history" role="status">Đang tìm cuộc trò chuyện…</p>}
        {currentSearch?.error && <p role="alert" className="alert">{currentSearch.error} <button type="button" onClick={() => void loadConversationSearch(searchTerm)}>Thử lại</button></p>}
        {!searchPending && currentSearch && !currentSearch.error && !currentSearch.items.length && <p className="empty-history" role="status">Không tìm thấy cuộc trò chuyện.</p>}
      </div>
      {visibleNextOffset !== null && <button type="button" className="load-more" disabled={searchPending} onClick={() => {
        if (searching) void loadConversationSearch(searchTerm, visibleNextOffset)
        else void loadConversations(visibleNextOffset).catch((reason) => setError(reason instanceof ApiError ? reason.message : 'Không thể tải cuộc trò chuyện.'))
      }}>{searchPending ? 'Đang tải…' : 'Tải thêm'}</button>}
      <footer><button onClick={() => void onSignOut()}>Đăng xuất</button></footer>
    </aside>
    <section className="chat-pane">{connectionStatus !== 'connected' && <div className="connection-notice" role="status"><span>{connectionStatus === 'disconnected' ? 'Chưa kết nối được tin nhắn trực tiếp.' : 'Đang kết nối lại tin nhắn…'}</span>{connectionStatus === 'disconnected' && <button type="button" onClick={() => void reconnect()}>Thử lại</button>}</div>}{error && <p className="alert">{error}</p>}{active ? <>
      <header className="chat-header"><button className="mobile-back" aria-label="Quay lại danh sách" onClick={() => setActiveId(null)}>‹</button><ConversationAvatar conversation={active} profiles={profiles} isOnline={Boolean(active.participantUserId && onlineIds.has(active.participantUserId))} /><div><strong>{displayConversation(active, profiles)}</strong><small>{active.type === 'group' ? `${active.participants.length} thành viên` : onlineIds.has(active.participantUserId ?? '') ? 'Đang hoạt động' : 'Ngoại tuyến'}</small></div><div className="chat-actions"><button type="button" title="Thông tin cuộc trò chuyện" aria-label="Thông tin cuộc trò chuyện" onClick={() => document.body.classList.toggle('details-open')}>ⓘ</button></div><button className="mobile-details" onClick={() => document.body.classList.toggle('details-open')}>ⓘ</button></header>
      <div ref={messageListRef} className="message-list" aria-busy={isLoadingMessages || isLoadingMoreMessages} onScroll={() => {
        const viewport = messageListRef.current
        if (!viewport) return
        autoScrollRef.current = viewport.scrollHeight - viewport.scrollTop - viewport.clientHeight < 64
        if (autoScrollRef.current) setHasNewMessages(false)
        readVisibleMessages()
      }}>
        {isLoadingMessages && <p role="status">Đang tải tin nhắn…</p>}
        {messagesError && <div role="alert" className="alert">{messagesError}<button type="button" onClick={() => activeId && void loadMessages(activeId)}>Thử lại</button></div>}
        {nextMessageOffset !== null && <button className="load-more" disabled={isLoadingMessages || isLoadingMoreMessages} onClick={() => activeId && void loadMessages(activeId, nextMessageOffset)}>{isLoadingMoreMessages ? 'Đang tải…' : 'Tải tin cũ hơn'}</button>}
        {!isLoadingMessages && !messagesError && messages.length === 0 && <p className="empty-history">Chưa có tin nhắn. Hãy gửi lời chào.</p>}
        {messages.map((message, index) => {
          const status = deliveryStatus(message)
          const readers: SeenReader[] = active.type === 'group'
            ? active.participants
                .filter((participant) => participant.userId !== session.user.id && participant.lastReadMessageId === message.id)
                .map((participant) => {
                  const readerProfile = profiles.get(participant.userId)
                  return { userId: participant.userId, name: readerProfile?.displayName ?? 'Người dùng', avatarUrl: readerProfile?.avatarUrl, readAtUtc: participant.lastReadAtUtc }
                })
            : status === 'seen' && active.participantUserId
              ? [{
                  userId: active.participantUserId,
                  name: displayConversation(active, profiles),
                  avatarUrl: profiles.get(active.participantUserId)?.avatarUrl,
                  readAtUtc: message.readAtUtc,
                }]
              : []
          return <Fragment key={message.id}>
            {(index === 0 || !sameMessageDay(messages[index - 1].createdAtUtc, message.createdAtUtc)) && <div className="message-day"><time dateTime={message.createdAtUtc} title={messageFullTime(message.createdAtUtc)}>{messageDay(message.createdAtUtc)}</time></div>}
            <MessageBubble message={message} mine={message.senderUserId === session.user.id} ownReaction={message.reactions?.find((reaction) => reaction.userId === session.user.id)?.type} avatar={<ConversationAvatar conversation={active} profiles={profiles} />} deliveryStatus={status} seenReaders={readers} onReply={() => setReplyTo(message)} onReact={(type) => updateMessageReaction(message, type)} onEdit={() => setEditingMessage(message)} onDelete={() => setConfirmation({ title: 'Gỡ tin nhắn?', description: 'Tin nhắn sẽ bị gỡ khỏi cuộc trò chuyện.', confirmLabel: 'Gỡ tin nhắn', onConfirm: () => deleteMessage(message) })} onOpenLightbox={(images, imageIndex) => setLightbox({ images, index: imageIndex })} />
          </Fragment>
        })}
        {typingUserIds.length > 0 && (() => {
          const typingProfile = profiles.get(typingUserIds[0])
          const typingName = typingProfile?.displayName ?? displayConversation(active, profiles)
          return <div className="message-row typing-row" role="status" aria-live="polite" aria-label={`${typingName} đang nhập`}>
            <span className="message-avatar"><Avatar name={typingName} url={typingProfile?.avatarUrl} /></span>
            <div className="message-stack">
              <div className="bubble typing-bubble"><span className="typing-dot" /><span className="typing-dot" /><span className="typing-dot" /></div>
            </div>
          </div>
        })()}
      </div>
      {hasNewMessages && <button type="button" className="new-messages" onClick={() => { autoScrollRef.current = true; if (messageListRef.current) messageListRef.current.scrollTop = messageListRef.current.scrollHeight; setHasNewMessages(false); readVisibleMessages() }}>Có tin nhắn mới ↓</button>}
      {readError && <p role="alert" className="alert">{readError}<button type="button" onClick={readVisibleMessages}>Thử lại</button></p>}
      <Composer key={active.id} conversationId={active.id} sending={sendingConversationIds.has(active.id)} draft={drafts.get(active.id) ?? emptyDraft} onDraftChange={(draft) => setDrafts(current => new Map(current).set(active.id, draft))} replyTo={replyTo} onCancelReply={() => setReplyTo(null)} onSend={send} onTyping={sendTyping} />
    </> : <div className="empty-chat"><div>💬</div><h1>Chọn một cuộc trò chuyện</h1><p>Hoặc tạo tin nhắn mới để bắt đầu.</p><button className="primary" onClick={() => setShowCreate(true)}>Tin nhắn mới</button></div>}</section>
    <aside className="details-pane">{active ? <><header><button className="close-details" onClick={() => document.body.classList.remove('details-open')}>×</button><ConversationAvatar conversation={active} profiles={profiles} isOnline={Boolean(active.participantUserId && onlineIds.has(active.participantUserId))} /><h2>{displayConversation(active, profiles)}</h2><p>{active.type === 'group' ? `${active.participants.length} thành viên` : onlineIds.has(active.participantUserId ?? '') ? 'Đang hoạt động' : 'Ngoại tuyến'}</p><div className="profile-shortcuts">{activeProfileUrl ? <a href={activeProfileUrl} target="_blank" rel="noreferrer" title="Trang cá nhân">◉<span>Trang cá nhân</span></a> : <button type="button" disabled title="Nhóm không có trang cá nhân">◉<span>Trang cá nhân</span></button>}<button type="button" title="Tắt thông báo 8 giờ" onClick={() => void muteConversation(active).catch((reason) => setError(reason instanceof ApiError ? reason.message : 'Không thể tắt thông báo.'))}>♟<span>Tắt thông báo</span></button><button type="button" title="Tìm trong đoạn chat" onClick={() => setShowMessageSearch(true)}>⌕<span>Tìm kiếm</span></button></div>{active.type === 'group' && <><input ref={groupPhotoInputRef} className="sr-only" type="file" accept="image/jpeg,image/png,image/webp" onChange={(event) => { const file = event.target.files?.[0]; event.currentTarget.value = ''; if (file) void updateGroupPhoto(file).catch((reason) => setError(reason.message)) }} /><button onClick={() => setShowRenameGroup(true)}>Đổi tên</button><button onClick={() => groupPhotoInputRef.current?.click()}>Đổi ảnh</button></>}</header>
      <section><h3>Thành viên ({active.participants.length})</h3>{active.participants.map((participant) => <ParticipantRow key={participant.userId} participant={participant} profile={profiles.get(participant.userId)} currentUserId={session.user.id} isOnline={onlineIds.has(participant.userId)} canManage={myParticipant?.role === 'owner' || myParticipant?.role === 'admin'} onManage={(action) => {
        if (action === 'remove') setConfirmation({ title: 'Xóa thành viên?', description: `Xóa ${profiles.get(participant.userId)?.displayName ?? 'thành viên'} khỏi nhóm này.`, confirmLabel: 'Xóa thành viên', onConfirm: () => manageParticipant(participant, action) })
        else if (action === 'owner') setConfirmation({ title: 'Chuyển quyền sở hữu?', description: `Bạn sẽ chuyển quyền sở hữu nhóm cho ${profiles.get(participant.userId)?.displayName ?? 'thành viên này'}.`, confirmLabel: 'Chuyển quyền', onConfirm: () => manageParticipant(participant, action) })
        else void manageParticipant(participant, action).catch((reason) => setError(reason instanceof ApiError ? reason.message : 'Không thể cập nhật thành viên.'))
      }} />)}
      {active.type === 'group' && (myParticipant?.role === 'owner' || myParticipant?.role === 'admin') && <button className="secondary" onClick={() => setShowAddParticipants(true)}>Thêm thành viên</button>}</section>
      <section className="conversation-settings"><h3>Tùy chỉnh đoạn chat</h3><button className="secondary" onClick={() => void setConversationArchived(active, !active.isArchived).catch((reason) => setError(reason instanceof ApiError ? reason.message : 'Không thể cập nhật cuộc trò chuyện.'))}>{active.isArchived ? 'Bỏ lưu trữ' : 'Lưu trữ'}</button><button className="secondary" onClick={() => void muteConversation(active).catch((reason) => setError(reason instanceof ApiError ? reason.message : 'Không thể tắt thông báo.'))}>Tắt thông báo 8 giờ</button>{active.type === 'group' && myParticipant?.role !== 'owner' && <button className="danger" onClick={() => setConfirmation({ title: 'Rời nhóm?', description: 'Bạn sẽ không còn nhận được tin nhắn từ nhóm này.', confirmLabel: 'Rời nhóm', onConfirm: leave })}>Rời nhóm</button>}</section>
    </> : <p className="details-placeholder">Thông tin cuộc trò chuyện sẽ hiển thị ở đây.</p>}</aside>
    {showCreate && <CreateConversation onClose={() => setShowCreate(false)} onDirect={createDirect} onGroup={createGroup} />}
    {showAddParticipants && active && <AddParticipantsDialog conversation={active} onClose={() => setShowAddParticipants(false)} onAdd={addParticipants} />}
    {showRenameGroup && active?.type === 'group' && <RenameGroupDialog currentTitle={active.title ?? ''} onClose={() => setShowRenameGroup(false)} onSave={updateGroupTitle} />}
    {showMessageSearch && active && <SearchConversationDialog conversationId={active.id} onClose={() => setShowMessageSearch(false)} onSelect={(message) => setMessages((current) => upsertMessage(current, message))} />}
    {editingMessage && <EditMessageDialog message={editingMessage} onClose={() => setEditingMessage(null)} onSave={(content) => editMessage(editingMessage, content)} />}
    {confirmation && <ConfirmDialog {...confirmation} onClose={() => setConfirmation(null)} onConfirm={async () => { try { await confirmation.onConfirm() } catch (reason) { setError(reason instanceof ApiError ? reason.message : 'Không thể thực hiện thao tác.'); throw reason } }} />}
    {lightbox && <ChatImageLightbox images={lightbox.images} initialIndex={lightbox.index} onClose={() => setLightbox(null)} />}
  </main>
}

function ParticipantRow({ participant, profile, currentUserId, isOnline, canManage, onManage }: { participant: Participant; profile?: UserProfile; currentUserId: string; isOnline: boolean; canManage: boolean; onManage: (action: 'remove' | 'admin' | 'member' | 'owner') => void }) {
  const name = participant.userId === currentUserId ? 'Bạn' : participant.nickname ?? profile?.displayName ?? 'Thành viên'
  const avatarUrl = profile?.avatarUrl
  const role = participant.role === 'owner' ? 'Chủ nhóm' : participant.role === 'admin' ? 'Quản trị viên' : 'Thành viên'
  return <div className="participant"><span className={`presence ${isOnline ? 'online' : ''}`} /><Avatar name={name} url={avatarUrl} /><div><b>{name}</b><small>{role}</small>{participant.lastReadAtUtc && <small>Đã xem <time dateTime={participant.lastReadAtUtc} title={messageFullTime(participant.lastReadAtUtc)}>{messageDay(participant.lastReadAtUtc)} · {messageClock(participant.lastReadAtUtc)}</time></small>}</div>
    {canManage && participant.userId !== currentUserId && participant.role !== 'owner' && <select aria-label={`Quản lý ${name}`} defaultValue="" onChange={(event) => { const action = event.target.value as 'remove' | 'admin' | 'member' | 'owner'; if (action) onManage(action); event.currentTarget.value = '' }}><option value="">⋯</option><option value="admin">Đặt quản trị viên</option><option value="member">Đặt thành viên</option><option value="owner">Chuyển quyền sở hữu</option><option value="remove">Xóa</option></select>}
  </div>
}

export function App() {
  const [session, setSession] = useState<AuthSession | null>(() => getSession())
  const signOut = async () => { try { if (session) await authApi.logout(session.refreshToken) } finally { clearSession(); setSession(null) } }
  return session ? <AppShell key={session.user.id} session={session} onSignOut={signOut} /> : <LoginPage onSession={setSession} />
}
