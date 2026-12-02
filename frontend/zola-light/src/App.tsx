import { HubConnectionBuilder, HubConnectionState, LogLevel } from '@microsoft/signalr'
import { Fragment, useCallback, useEffect, useId, useLayoutEffect, useMemo, useRef, useState } from 'react'
import { conversationTime, messageClock, messageDay, messageFullTime, sameMessageDay } from './messageTime'
import {
  ApiError,
  apiBaseUrl,
  authApi,
  clearSession,
  getSession,
  messengerApi,
  resolveApiUrl,
  saveSession,
  type AuthSession,
  type Conversation,
  type Message,
  type Participant,
  type UserProfile,
} from './api'

const reactions = ['like', 'love', 'haha', 'wow', 'sad', 'angry']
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

function Login({ onSession }: { onSession: (session: AuthSession) => void }) {
  const googleQuery = new URLSearchParams(window.location.search)
  const googleCompletionCode = googleQuery.get('provider') === 'google' ? googleQuery.get('code') : null
  const googleMode = googleQuery.get('mode')
  const googleLinkMode = googleMode === 'link'
  const [identifier, setIdentifier] = useState(() => googleLinkMode ? googleQuery.get('email') ?? '' : '')
  const [password, setPassword] = useState('')
  const [dateOfBirth, setDateOfBirth] = useState('')
  const [gender, setGender] = useState('')
  const [error, setError] = useState<string | null>(null)
  const [busy, setBusy] = useState(false)
  const [challenge, setChallenge] = useState<string | null>(null)
  const [code, setCode] = useState('')
  const [googleEnabled, setGoogleEnabled] = useState(false)
  const [googleLink] = useState(() =>
    googleLinkMode && googleCompletionCode ? { code: googleCompletionCode, email: googleQuery.get('email') ?? '' } : null)
  const [googleRegistrationCode, setGoogleRegistrationCode] = useState(() =>
    googleMode === 'register' ? googleCompletionCode : null)
  const completedGoogleCodes = useRef(new Set<string>())
  const isEmbeddedBrowser = /\b(Zalo|FBAN|FBAV|Messenger)\b/i.test(navigator.userAgent)

  useEffect(() => {
    let active = true
    void authApi.providers().then((providers) => {
      if (active) setGoogleEnabled(providers.google)
    }).catch(() => {
      if (active) setGoogleEnabled(false)
    })
    return () => { active = false }
  }, [])

  useEffect(() => {
    if (!googleCompletionCode || completedGoogleCodes.current.has(googleCompletionCode)) return
    completedGoogleCodes.current.add(googleCompletionCode)
    window.history.replaceState({}, document.title, window.location.pathname)
    if (googleMode === 'link' || googleMode === 'register') return

    let active = true
    void authApi.completeGoogle(googleCompletionCode).then((result) => {
      if (!active) return
      if ('twoFactorRequired' in result) setChallenge(result.challenge)
      else { saveSession(result); onSession(result) }
    }).catch((reason) => {
      if (active) setError(reason instanceof ApiError ? reason.message : 'Không thể hoàn tất đăng nhập Google.')
    })
    return () => { active = false }
  }, [googleCompletionCode, googleMode, onSession])

  const submit = async (event: React.FormEvent) => {
    event.preventDefault()
    setBusy(true)
    setError(null)
    try {
      const session = googleRegistrationCode
        ? await authApi.completeGoogle(googleRegistrationCode, { dateOfBirth, gender })
        : googleLink
          ? await authApi.linkGoogle(googleLink.code, password)
          : await authApi.login(identifier, password)
      if (googleRegistrationCode) setGoogleRegistrationCode(null)
      if ('twoFactorRequired' in session) setChallenge(session.challenge)
      else { saveSession(session); onSession(session) }
    } catch (reason) {
      setError(reason instanceof ApiError ? reason.message : 'Không thể đăng nhập.')
    } finally {
      setBusy(false)
    }
  }
  return <main className="login-shell"><form className="login-card" onSubmit={submit}>
    <div className="brand-mark">z</div><h1>Zola Light</h1>
    <p>{googleRegistrationCode ? 'Tạo tài khoản bằng Google' : googleLink ? `Xác nhận mật khẩu Fookbase cho ${googleLink.email}.` : 'Đăng nhập bằng tài khoản Fookbase của bạn.'}</p>
    {error && <p className="alert">{error}</p>}
    {challenge ? <>
      <label>Mã xác thực<input autoFocus autoComplete="one-time-code" value={code} onChange={(event) => setCode(event.target.value)} required /></label>
      <button type="button" className="primary" disabled={busy || !code} onClick={() => { setBusy(true); void authApi.verifyTwoFactor(challenge, code).then((next) => { saveSession(next); onSession(next) }).catch((reason) => setError(reason instanceof ApiError ? reason.message : 'Mã không hợp lệ.')).finally(() => setBusy(false)) }}>Xác minh</button>
    </> : googleRegistrationCode ? <>
      <label>Ngày sinh<input type="date" autoComplete="bday" value={dateOfBirth} onChange={(event) => setDateOfBirth(event.target.value)} required /></label>
      <label>
        Giới tính
        <select value={gender} onChange={(event) => setGender(event.target.value)} required>
          <option value="" disabled>Chọn giới tính</option>
          <option value="female">Nữ</option>
          <option value="male">Nam</option>
          <option value="other">Khác</option>
          <option value="preferNotToSay">Không muốn tiết lộ</option>
        </select>
      </label>
      <button className="primary" disabled={busy}>{busy ? 'Đang xử lý…' : 'Tạo tài khoản'}</button>
      <button type="button" className="google-login" disabled={busy} onClick={() => {
        setGoogleRegistrationCode(null)
        setDateOfBirth('')
        setGender('')
        setError(null)
      }}>Quay lại đăng nhập</button>
    </> : <>
      <label>Email hoặc số điện thoại<input autoComplete="username" value={identifier} onChange={(event) => setIdentifier(event.target.value)} readOnly={Boolean(googleLink)} required /></label>
      <label>Mật khẩu<input autoComplete="current-password" type="password" value={password} onChange={(event) => setPassword(event.target.value)} required /></label>
      <button className="primary" disabled={busy}>{busy ? 'Đang đăng nhập…' : googleLink ? 'Tiếp tục với Google' : 'Đăng nhập'}</button>
      {!googleLink && googleEnabled && <>
        <div className="login-separator"><span />HOẶC<span /></div>
        {isEmbeddedBrowser ? <p className="google-webview-notice">Hãy mở trang này bằng Chrome hoặc Safari để đăng nhập Google.</p> : <button type="button" className="google-login" onClick={() => window.location.assign(`${apiBaseUrl}/api/auth/google/start?client=zola-light`)}><span>G</span>Tiếp tục với Google</button>}
      </>}
    </>}
    <a href={import.meta.env.VITE_WEB_URL ?? 'http://localhost:5173'}>Quay lại Fookbase</a>
  </form></main>
}

interface ConversationDraft { content: string; files: File[] }
const emptyDraft: ConversationDraft = { content: '', files: [] }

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
  return <div className="composer">
    {sendError && <p className="alert" role="alert">{sendError}</p>}
    {replyTo && <div className="replying">Đang trả lời: {replyTo.content ?? 'Tin nhắn đã gỡ'} <button onClick={onCancelReply}>×</button></div>}
    {files.length > 0 && <div className="pending-files">{files.map((file, index) => <span key={`${file.name}-${index}`}>{file.name}</span>)} <button disabled={isBusy} onClick={() => onDraftChange({ content, files: [] })}>Xóa</button></div>}
    <div className="composer-row">
      <input ref={inputRef} type="file" accept="image/jpeg,image/png,image/webp,video/mp4,video/webm" multiple hidden disabled={isBusy} onChange={(event) => { onDraftChange({ content, files: Array.from(event.target.files ?? []) }); event.currentTarget.value = '' }} />
      <div className="composer-tools"><button className="composer-tool" type="button" title="Đính kèm ảnh hoặc video" aria-label="Đính kèm ảnh hoặc video" disabled={isBusy} onClick={() => inputRef.current?.click()}>▣</button><button className="composer-tool" type="button" title="Gửi ảnh" aria-label="Gửi ảnh" disabled={isBusy} onClick={() => inputRef.current?.click()}>▧</button><span className="composer-gif" aria-hidden="true">GIF</span></div>
      <textarea value={content} rows={1} disabled={isBusy} placeholder="Aa" aria-label="Nhập tin nhắn" onChange={(event) => { onDraftChange({ content: event.target.value, files }); onTyping() }} onKeyDown={(event) => { if (event.key === 'Enter' && !event.shiftKey && !event.nativeEvent.isComposing) { event.preventDefault(); void send() } }} />
      <button className="composer-tool emoji-tool" type="button" title="Biểu tượng cảm xúc" aria-label="Biểu tượng cảm xúc" aria-expanded={showEmojiPicker} disabled={isBusy} onClick={() => setShowEmojiPicker((current) => !current)}>☺</button>
      <button className="primary send" aria-label="Gửi tin nhắn" disabled={isBusy || (!content.trim() && files.length === 0)} onClick={() => void send()}>{content.trim() || files.length ? '➤' : '👍'}</button>
    </div>
    {showEmojiPicker && <div className="emoji-picker" role="dialog" aria-label="Chọn biểu tượng cảm xúc">{composerEmojis.map((emoji) => <button key={emoji} type="button" disabled={isBusy} onClick={() => { onDraftChange({ content: `${content}${emoji}`, files }); setShowEmojiPicker(false) }}>{emoji}</button>)}</div>}
    <span className="sr-only">Conversation {conversationId}</span>
  </div>
}

function MessageBubble({ message, mine, avatar, deliveryStatus, onReply, onEdit, onDelete, onReact }: {
  message: Message; mine: boolean; avatar?: React.ReactNode; deliveryStatus?: 'sending' | 'sent' | 'seen'; onReply: () => void; onEdit: () => void; onDelete: () => void; onReact: (type: string) => void
}) {
  const [showActions, setShowActions] = useState(false)
  const actionsId = useId()
  const actionButtonRef = useRef<HTMLButtonElement>(null)
  return <article className={`message-row ${mine ? 'mine' : ''}`} data-message-id={message.id} title={messageFullTime(message.createdAtUtc)} onBlur={(event) => { if (!event.currentTarget.contains(event.relatedTarget)) setShowActions(false) }} onKeyDown={(event) => { if (event.key === 'Escape' && showActions) { event.stopPropagation(); setShowActions(false); actionButtonRef.current?.focus() } }}>
    {!mine && <span className="message-avatar">{avatar}</span>}
    <div className="message-stack">
      {message.replyTo && <div className="reply-preview">↪ {message.replyTo.isDeleted ? 'Tin nhắn đã gỡ' : message.replyTo.content ?? 'Media'}</div>}
      {message.story && <div className={`story-preview ${message.story.isAvailable ? '' : 'unavailable'}`}>
        <span>{message.story.isAvailable ? '◉' : '◌'}</span>
        <span><b>{message.story.isAvailable ? 'Story' : 'Story không khả dụng'}</b><small>{message.story.isAvailable ? message.story.caption ?? (message.story.mediaType === 'video' ? 'Video Story' : 'Ảnh Story') : 'Story này đã hết hạn hoặc bạn không còn quyền xem.'}</small></span>
      </div>}
      <div className={`bubble ${message.deletedAtUtc ? 'deleted' : ''}`}>
        {message.deletedAtUtc ? 'Tin nhắn đã được gỡ' : <>
          {message.content && <span>{message.content}</span>}
          {message.attachments?.length > 0 && <div className="attachment-list">{message.attachments.map((attachment) => <Attachment key={attachment.mediaId} mediaId={attachment.mediaId} />)}</div>}
        </>}
      </div>
      {message.reactions?.length > 0 && <div className="reactions">{message.reactions.map((reaction) => <span key={`${reaction.userId}-${reaction.type}`}>{reaction.type}</span>)}</div>}
      {deliveryStatus && <small className="delivery-status">{deliveryStatus === 'sending' ? 'Đang gửi' : deliveryStatus === 'seen' ? 'Đã xem' : 'Đã gửi'}</small>}
    </div>
    {!message.deletedAtUtc && <div className="message-options"><button ref={actionButtonRef} type="button" className="message-options-toggle" aria-label="Tùy chọn tin nhắn" aria-expanded={showActions} aria-controls={actionsId} onClick={() => setShowActions((current) => !current)}>⋯</button>{showActions && <div id={actionsId} className="message-actions">
      <button type="button" title="Trả lời" aria-label="Trả lời tin nhắn" onClick={() => { onReply(); setShowActions(false) }}>↪</button>
      <select aria-label="Phản ứng" defaultValue="" onChange={(event) => { if (event.target.value) onReact(event.target.value); event.currentTarget.value = '' }}><option value="">☺</option>{reactions.map((reaction) => <option key={reaction} value={reaction}>{reaction}</option>)}</select>
      {mine && <><button type="button" title="Sửa" aria-label="Sửa tin nhắn" onClick={onEdit}>✎</button><button type="button" title="Gỡ" aria-label="Gỡ tin nhắn" onClick={onDelete}>×</button></>}
    </div>}</div>}
  </article>
}

function Attachment({ mediaId }: { mediaId: string }) {
  const [url, setUrl] = useState<string | null>(null)
  const [failed, setFailed] = useState(false)
  const [attempt, setAttempt] = useState(0)
  useEffect(() => {
    let alive = true
    setUrl(null)
    setFailed(false)
    void messengerApi.mediaUrl(mediaId).then((value) => { if (alive) setUrl(value) }).catch(() => { if (alive) setFailed(true) })
    return () => { alive = false }
  }, [mediaId, attempt])
  if (failed) return <span className="attachment-loading" role="alert">Không thể tải tệp đính kèm. <button type="button" onClick={() => setAttempt((current) => current + 1)}>Thử lại</button></span>
  return url ? <a href={url} target="_blank" rel="noreferrer"><img src={url} alt="Tệp đính kèm" onError={() => setFailed(true)} /></a> : <span className="attachment-loading" role="status">Đang tải media…</span>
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
    const timeout = window.setTimeout(() => void messengerApi.searchUsers(search).then((result) => setUsers(result.items)).catch(() => setUsers([])), 250)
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
    <label>Tìm người dùng<input autoFocus value={search} onChange={(event) => setSearch(event.target.value)} placeholder="Tên hoặc username" /></label>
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
    const timeout = window.setTimeout(() => void messengerApi.searchUsers(search).then((result) => setUsers(result.items.filter((user) => !existingUserIds.has(user.userId)))).catch(() => setUsers([])), 250)
    return () => window.clearTimeout(timeout)
  }, [search, conversation.id])
  const add = async () => {
    if (selected.length === 0) return
    setBusy(true)
    try { await onAdd(selected.map((user) => user.userId)); onClose() } finally { setBusy(false) }
  }
  return <Modal title="Thêm thành viên" onClose={onClose}>
    <label>Tìm người dùng<input autoFocus value={search} onChange={(event) => setSearch(event.target.value)} placeholder="Tên hoặc username" /></label>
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

function ConversationAvatar({ conversation, profiles }: { conversation: Conversation; profiles?: ReadonlyMap<string, UserProfile> }) {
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
  return <Avatar name={displayConversation(conversation, profiles)} url={url ?? directProfile?.avatarUrl} />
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
  const [nextConversationCursor, setNextConversationCursor] = useState<string | null>(null)
  const [activeId, setActiveId] = useState<string | null>(null)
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
  const [nextMessageCursor, setNextMessageCursor] = useState<string | null>(null)
  const [hasMoreMessages, setHasMoreMessages] = useState(false)
  const [sendingMessageIds, setSendingMessageIds] = useState<ReadonlySet<string>>(new Set())
  const [replyTo, setReplyTo] = useState<Message | null>(null)
  const [typing, setTyping] = useState(false)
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
  const allConversations = useMemo(() => [...conversations, ...archivedConversations], [archivedConversations, conversations])
  const active = allConversations.find((conversation) => conversation.id === activeId) ?? null
  const currentUserProfile = profiles.get(session.user.id)

  useEffect(() => {
    let isCurrent = true
    void messengerApi.currentUser().then((profile) => {
      if (isCurrent) setProfiles((current) => new Map(current).set(profile.userId, profile))
    }).catch(() => undefined)
    return () => { isCurrent = false }
  }, [])

  const loadConversations = useCallback(async (before?: string) => {
    const page = await messengerApi.conversations(before)
    setConversations((current) => before ? [...current, ...page.items.filter((item) => !current.some((existing) => existing.id === item.id))] : page.items)
    setNextConversationCursor(page.nextCursor)
    if (!before && !conversationListLoadedRef.current) {
      conversationListLoadedRef.current = true
      setActiveId((current) => current ?? page.items[0]?.id ?? null)
    }
  }, [])
  const loadArchivedConversations = useCallback(async () => {
    const page = await messengerApi.conversations(undefined, true)
    setArchivedConversations(page.items.filter((item) => item.isArchived))
  }, [])
  const loadMessages = useCallback(async (conversationId: string, before?: string) => {
    if (activeIdRef.current !== conversationId || messagesPendingRef.current) return
    const generation = messageSessionRef.current
    messagesPendingRef.current = true
    setMessagesError(null)
    if (before) setIsLoadingMoreMessages(true)
    else setIsLoadingMessages(!historyLoadedRef.current)
    try {
      const page = await messengerApi.messages(conversationId, before)
      if (generation !== messageSessionRef.current || activeIdRef.current !== conversationId) return
      if (before && messageListRef.current) prependScrollRef.current = { top: messageListRef.current.scrollTop, height: messageListRef.current.scrollHeight }
      setMessages((current) => page.items.reduce(upsertMessage, current))
      if (before || !historyLoadedRef.current) {
        setNextMessageCursor(page.nextCursor)
        setHasMoreMessages(page.hasMore)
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
    setNextMessageCursor(null)
    setHasMoreMessages(false)
    setIsLoadingMessages(Boolean(activeId))
    setIsLoadingMoreMessages(false)
    setMessagesError(null)
    setReadError(null)
    setHasNewMessages(false)
    setReplyTo(null)
    setTyping(false)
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
  }, [messages, readVisibleMessages])
  useEffect(() => {
    document.addEventListener('visibilitychange', readVisibleMessages)
    return () => document.removeEventListener('visibilitychange', readVisibleMessages)
  }, [readVisibleMessages])
  useEffect(() => {
    let isCurrent = true
    const connection = new HubConnectionBuilder().withUrl(`${apiBaseUrl}/hubs/messages`, { accessTokenFactory: () => getSession()?.accessToken ?? '' }).withAutomaticReconnect().configureLogging(import.meta.env.DEV ? LogLevel.Warning : LogLevel.Error).build()
    connectionRef.current = connection
    connection.on('MessageCreated', (message: Message) => { if (message.conversationId === activeIdRef.current) { if (!autoScrollRef.current) setHasNewMessages(true); setMessages((current) => upsertMessage(current, message)) }; void refreshConversationLists().catch(() => undefined) })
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
    connection.on('ConversationCreated', () => void refreshConversationLists().catch(() => undefined))
    connection.on('ConversationUpdated', () => { void refreshConversationLists().catch(() => undefined) })
    connection.on('ParticipantRemoved', (event: { conversationId: string; userId: string }) => { if (event.userId === session.user.id) { setConversations((current) => current.filter((conversation) => conversation.id !== event.conversationId)); setActiveId((current) => current === event.conversationId ? null : current) } else void loadConversations().catch(() => undefined) })
    connection.on('TypingChanged', (event: { conversationId: string; senderUserId: string; isTyping: boolean }) => { if (event.conversationId === activeIdRef.current && event.senderUserId !== session.user.id) { setTyping(event.isTyping); window.setTimeout(() => { if (isCurrent && event.conversationId === activeIdRef.current) setTyping(false) }, 3000) } })
    connection.on('PresenceSnapshot', (snapshot: { userIds: string[] }) => setOnlineIds(new Set(snapshot.userIds)))
    connection.on('PresenceChanged', (event: { userId: string; isOnline: boolean }) => setOnlineIds((current) => {
      const next = new Set(current)
      if (event.isOnline) next.add(event.userId)
      else next.delete(event.userId)
      return next
    }))
    connection.onreconnecting(() => { if (isCurrent) { setConnectionStatus('reconnecting'); setOnlineIds(new Set()) } })
    connection.onclose(() => { if (isCurrent) { setConnectionStatus('disconnected'); setOnlineIds(new Set()) } })
    connection.onreconnected(() => { if (!isCurrent) return; setConnectionStatus('connected'); void refreshConversationLists().catch(() => undefined); if (activeIdRef.current) void loadMessages(activeIdRef.current) })
    void connection.start().then(() => { if (isCurrent) setConnectionStatus('connected') }).catch(() => { if (isCurrent) setConnectionStatus('disconnected') })
    return () => { isCurrent = false; void connection.stop().catch(() => undefined); if (connectionRef.current === connection) connectionRef.current = null }
  }, [loadMessages, refreshConversationLists, session.user.id])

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
  const createDirect = async (userId: string) => { const conversation = await messengerApi.direct(userId); await refreshConversationLists(); setActiveId(conversation.id) }
  const createGroup = async (title: string, userIds: string[]) => { const conversation = await messengerApi.group(title, userIds); await refreshConversationLists(); setActiveId(conversation.id) }
  const setConversationArchived = async (conversation: Conversation, archived: boolean) => {
    await messengerApi.updateConversation(conversation.id, { archived })
    await refreshConversationLists()
  }
  const muteConversation = async (conversation: Conversation) => {
    await messengerApi.updateConversation(conversation.id, { mutedUntilUtc: new Date(Date.now() + 8 * 60 * 60 * 1000).toISOString() })
    await refreshConversationLists()
  }
  const updateGroupTitle = async (title: string) => { if (!active || active.type !== 'group') return; const updated = await messengerApi.updateConversation(active.id, { title }); setConversations((current) => current.map((item) => item.id === updated.id ? updated : item)) }
  const updateGroupPhoto = async (file: File) => {
    if (!active || active.type !== 'group') return
    const photoMediaId = await messengerApi.upload(file)
    const updated = await messengerApi.updateConversation(active.id, { photoMediaId })
    setConversations((current) => current.map((item) => item.id === updated.id ? updated : item))
  }
  const leave = async () => { if (!active) return; await messengerApi.leave(active.id); setConversations((current) => current.filter((item) => item.id !== active.id)); setActiveId(null) }
  const addParticipants = async (userIds: string[]) => { if (!active || userIds.length === 0) return; await messengerApi.addParticipants(active.id, userIds); const updated = await messengerApi.conversation(active.id); setConversations((current) => current.map((item) => item.id === active.id ? updated : item)) }
  const editMessage = async (message: Message, content: string) => { const updated = await messengerApi.edit(message.id, content); setMessages((current) => upsertMessage(current, updated)) }
  const deleteMessage = async (message: Message) => { await messengerApi.unsend(message.id); setMessages((current) => current.map((item) => item.id === message.id ? { ...item, content: null, attachments: [], reactions: [], deletedAtUtc: new Date().toISOString() } : item)) }
  const manageParticipant = async (participant: Participant, action: 'remove' | 'admin' | 'member' | 'owner') => {
    if (!active) return
    if (action === 'remove') await messengerApi.removeParticipant(active.id, participant.userId)
    if (action === 'admin' || action === 'member') await messengerApi.changeRole(active.id, participant.userId, action)
    if (action === 'owner') await messengerApi.transferOwnership(active.id, participant.userId)
    const updated = await messengerApi.conversation(active.id)
    setConversations((current) => current.map((item) => item.id === updated.id ? updated : item))
  }
  const myParticipant = active?.participants.find((participant) => participant.userId === session.user.id)
  const activeProfileUrl = active?.participantUserId ? `${import.meta.env.VITE_WEB_URL ?? 'http://localhost:5173'}/profile/${active.participantUserId}` : null
  const latestOwnMessageId = [...messages].reverse().find((message) => message.senderUserId === session.user.id && message.deletedAtUtc === null)?.id
  const deliveryStatus = (message: Message) => message.id !== latestOwnMessageId ? undefined : sendingMessageIds.has(message.id) ? 'sending' : message.readAtUtc ? 'seen' : 'sent'

  return <main className="zola-light-shell">
    <aside className="conversation-pane"><header className="pane-header"><div className="current-user"><Avatar name={currentUserProfile?.displayName ?? 'Tài khoản của bạn'} url={currentUserProfile?.avatarUrl} /><div><strong>{currentUserProfile?.displayName ?? 'Tài khoản của bạn'}</strong></div></div><button className="icon-button" title="Tin nhắn mới" onClick={() => setShowCreate(true)}>✎</button></header>
      <input className="conversation-filter" placeholder="Tìm cuộc trò chuyện" onChange={(event) => { const value = event.target.value.toLowerCase(); document.querySelectorAll<HTMLElement>('[data-conversation]').forEach((node) => { node.hidden = !node.dataset.conversation?.includes(value) }) }} />
      <div className="conversation-list">{conversations.map((conversation) => <button key={conversation.id} data-conversation={displayConversation(conversation, profiles).toLowerCase()} hidden={false} className={`conversation-item ${conversation.id === activeId ? 'selected' : ''}`} onClick={() => setActiveId(conversation.id)}>
        <ConversationAvatar conversation={conversation} profiles={profiles} /><span><b>{displayConversation(conversation, profiles)}</b><small>{messageSummary(conversation.lastMessage)}</small>{conversation.lastMessage && <time className="conversation-time" dateTime={conversation.lastMessage.createdAtUtc} title={messageFullTime(conversation.lastMessage.createdAtUtc)} aria-label={messageFullTime(conversation.lastMessage.createdAtUtc)}>{conversationTime(conversation.lastMessage.createdAtUtc)}</time>}</span>{conversation.unreadCount > 0 && <em>{conversation.unreadCount > 99 ? '99+' : conversation.unreadCount}</em>}</button>)}
        {archivedConversations.length > 0 && <section className="archived-conversations"><h2>Cuộc trò chuyện đã lưu trữ <span>{archivedConversations.length}</span></h2>{archivedConversations.map((conversation) => <div key={conversation.id} data-conversation={displayConversation(conversation, profiles).toLowerCase()} className={`archived-conversation ${conversation.id === activeId ? 'selected' : ''}`}>
          <button className="conversation-item" onClick={() => setActiveId(conversation.id)}><ConversationAvatar conversation={conversation} profiles={profiles} /><span><b>{displayConversation(conversation, profiles)}</b><small>{messageSummary(conversation.lastMessage)}</small>{conversation.lastMessage && <time className="conversation-time" dateTime={conversation.lastMessage.createdAtUtc} title={messageFullTime(conversation.lastMessage.createdAtUtc)} aria-label={messageFullTime(conversation.lastMessage.createdAtUtc)}>{conversationTime(conversation.lastMessage.createdAtUtc)}</time>}</span></button>
          <button className="unarchive-button" type="button" onClick={() => void setConversationArchived(conversation, false).catch((reason) => setError(reason instanceof ApiError ? reason.message : 'Không thể bỏ lưu trữ cuộc trò chuyện.'))}>Bỏ lưu trữ</button>
        </div>)}</section>}
      </div>
      {nextConversationCursor && <button className="load-more" onClick={() => void loadConversations(nextConversationCursor)}>Tải thêm</button>}
      <footer><button onClick={() => void onSignOut()}>Đăng xuất</button><a href={import.meta.env.VITE_WEB_URL ?? 'http://localhost:5173'}>Fookbase</a></footer>
    </aside>
    <section className="chat-pane">{connectionStatus !== 'connected' && <div className="connection-notice" role="status"><span>{connectionStatus === 'disconnected' ? 'Chưa kết nối được tin nhắn trực tiếp.' : 'Đang kết nối lại tin nhắn…'}</span>{connectionStatus === 'disconnected' && <button type="button" onClick={() => void reconnect()}>Thử lại</button>}</div>}{error && <p className="alert">{error}</p>}{active ? <>
      <header className="chat-header"><button className="mobile-back" aria-label="Quay lại danh sách" onClick={() => setActiveId(null)}>‹</button><ConversationAvatar conversation={active} profiles={profiles} /><div><strong>{displayConversation(active, profiles)}</strong><small>{typing ? 'đang nhập…' : active.type === 'group' ? `${active.participants.length} thành viên` : onlineIds.has(active.participantUserId ?? '') ? 'Đang hoạt động' : 'Ngoại tuyến'}</small></div><div className="chat-actions"><button type="button" title="Thông tin cuộc trò chuyện" aria-label="Thông tin cuộc trò chuyện" onClick={() => document.body.classList.toggle('details-open')}>ⓘ</button></div><button className="mobile-details" onClick={() => document.body.classList.toggle('details-open')}>ⓘ</button></header>
      <div ref={messageListRef} className="message-list" aria-busy={isLoadingMessages || isLoadingMoreMessages} onScroll={() => {
        const viewport = messageListRef.current
        if (!viewport) return
        autoScrollRef.current = viewport.scrollHeight - viewport.scrollTop - viewport.clientHeight < 64
        if (autoScrollRef.current) setHasNewMessages(false)
        readVisibleMessages()
      }}>
        {isLoadingMessages && <p role="status">Đang tải tin nhắn…</p>}
        {messagesError && <div role="alert" className="alert">{messagesError}<button type="button" onClick={() => activeId && void loadMessages(activeId)}>Thử lại</button></div>}
        {hasMoreMessages && <button className="load-more" disabled={isLoadingMessages || isLoadingMoreMessages} onClick={() => activeId && nextMessageCursor && void loadMessages(activeId, nextMessageCursor)}>{isLoadingMoreMessages ? 'Đang tải…' : 'Tải tin cũ hơn'}</button>}
        {!isLoadingMessages && !messagesError && messages.length === 0 && <p className="empty-history">Chưa có tin nhắn. Hãy gửi lời chào.</p>}
        {messages.map((message, index) => <Fragment key={message.id}>
          {(index === 0 || !sameMessageDay(messages[index - 1].createdAtUtc, message.createdAtUtc)) && <div className="message-day"><time dateTime={message.createdAtUtc} title={messageFullTime(message.createdAtUtc)}>{messageDay(message.createdAtUtc)}</time></div>}
          <MessageBubble message={message} mine={message.senderUserId === session.user.id} avatar={<ConversationAvatar conversation={active} profiles={profiles} />} deliveryStatus={deliveryStatus(message)} onReply={() => setReplyTo(message)} onReact={(type) => void messengerApi.react(message.id, type).catch((reason) => setError(reason.message))} onEdit={() => setEditingMessage(message)} onDelete={() => setConfirmation({ title: 'Gỡ tin nhắn?', description: 'Tin nhắn sẽ bị gỡ khỏi cuộc trò chuyện.', confirmLabel: 'Gỡ tin nhắn', onConfirm: () => deleteMessage(message) })} />
        </Fragment>)}
      </div>
      {hasNewMessages && <button type="button" className="new-messages" onClick={() => { autoScrollRef.current = true; if (messageListRef.current) messageListRef.current.scrollTop = messageListRef.current.scrollHeight; setHasNewMessages(false); readVisibleMessages() }}>Có tin nhắn mới ↓</button>}
      {readError && <p role="alert" className="alert">{readError}<button type="button" onClick={readVisibleMessages}>Thử lại</button></p>}
      <Composer key={active.id} conversationId={active.id} sending={sendingConversationIds.has(active.id)} draft={drafts.get(active.id) ?? emptyDraft} onDraftChange={(draft) => setDrafts(current => new Map(current).set(active.id, draft))} replyTo={replyTo} onCancelReply={() => setReplyTo(null)} onSend={send} onTyping={sendTyping} />
    </> : <div className="empty-chat"><div>💬</div><h1>Chọn một cuộc trò chuyện</h1><p>Hoặc tạo tin nhắn mới để bắt đầu.</p><button className="primary" onClick={() => setShowCreate(true)}>Tin nhắn mới</button></div>}</section>
    <aside className="details-pane">{active ? <><header><button className="close-details" onClick={() => document.body.classList.remove('details-open')}>×</button><ConversationAvatar conversation={active} profiles={profiles} /><h2>{displayConversation(active, profiles)}</h2><p>{active.type === 'group' ? `${active.participants.length} thành viên` : onlineIds.has(active.participantUserId ?? '') ? 'Đang hoạt động' : 'Ngoại tuyến'}</p><div className="profile-shortcuts">{activeProfileUrl ? <a href={activeProfileUrl} target="_blank" rel="noreferrer" title="Trang cá nhân">◉<span>Trang cá nhân</span></a> : <button type="button" disabled title="Nhóm không có trang cá nhân">◉<span>Trang cá nhân</span></button>}<button type="button" title="Tắt thông báo 8 giờ" onClick={() => void muteConversation(active).catch((reason) => setError(reason instanceof ApiError ? reason.message : 'Không thể tắt thông báo.'))}>♟<span>Tắt thông báo</span></button><button type="button" title="Tìm trong đoạn chat" onClick={() => setShowMessageSearch(true)}>⌕<span>Tìm kiếm</span></button></div>{active.type === 'group' && <><input ref={groupPhotoInputRef} className="sr-only" type="file" accept="image/jpeg,image/png,image/webp" onChange={(event) => { const file = event.target.files?.[0]; event.currentTarget.value = ''; if (file) void updateGroupPhoto(file).catch((reason) => setError(reason.message)) }} /><button onClick={() => setShowRenameGroup(true)}>Đổi tên</button><button onClick={() => groupPhotoInputRef.current?.click()}>Đổi ảnh</button></>}</header>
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
  return session ? <AppShell key={session.user.id} session={session} onSignOut={signOut} /> : <Login onSession={setSession} />
}
