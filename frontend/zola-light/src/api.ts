export const apiBaseUrl = import.meta.env.VITE_API_BASE_URL?.replace(/\/$/, '') ?? ''

export function resolveApiUrl(url: string) {
  return url.startsWith('/') ? `${apiBaseUrl}${url}` : url
}

const sessionKey = 'fookbase.zola-light.session'
let refreshPromise: Promise<AuthSession | null> | null = null

export interface AuthenticatedUser {
  id: string
  email: string
  username: string
  emailConfirmed: boolean
  roles: string[]
}

export interface AuthSession {
  user: AuthenticatedUser
  accessToken: string
  accessTokenExpiresAt: string
  refreshToken?: string
  refreshTokenExpiresAt: string
}
export interface TwoFactorChallenge { twoFactorRequired: true; challenge: string; expiresAtUtc: string }
export interface ExternalProviders { google: boolean }
export type GoogleLoginResponse = AuthSession | TwoFactorChallenge

export class ApiError extends Error {
  readonly status: number

  constructor(message: string, status: number) {
    super(message)
    this.name = 'ApiError'
    this.status = status
  }
}

export function getSession(): AuthSession | null {
  const value = localStorage.getItem(sessionKey)
  if (!value) return null
  try {
    return JSON.parse(value) as AuthSession
  } catch {
    localStorage.removeItem(sessionKey)
    return null
  }
}

export function saveSession(session: AuthSession) {
  const { refreshToken: _refreshToken, ...safeSession } = session
  localStorage.setItem(sessionKey, JSON.stringify(safeSession))
}

export function clearSession() {
  localStorage.removeItem(sessionKey)
}

async function refreshSession() {
  const session = getSession()
  if (!session) return null
  const response = await fetch(`${apiBaseUrl}/api/auth/refresh`, {
    method: 'POST',
    credentials: 'include',
    headers: {
      Accept: 'application/json',
      'Content-Type': 'application/json',
      'X-Fookbase-Auth-Transport': 'cookie:zola-light',
    },
    body: JSON.stringify(session.refreshToken ? { refreshToken: session.refreshToken } : {}),
  })
  const current = getSession()
  if (!current || current.user.id !== session.user.id || current.accessToken !== session.accessToken) {
    return current?.user.id === session.user.id ? current : null
  }
  if (response.status === 401 || response.status === 403) {
    clearSession()
    return null
  }
  if (!response.ok) {
    throw new ApiError('Không thể làm mới phiên đăng nhập. Vui lòng thử lại.', response.status)
  }
  const { data: next } = await response.json() as { data: AuthSession }
  if (getSession()?.accessToken !== session.accessToken) return null
  saveSession(next)
  return next
}

function refreshAuthSession() {
  if (!refreshPromise) {
    refreshPromise = refreshSession().finally(() => { refreshPromise = null })
  }
  return refreshPromise
}

export async function request<T>(path: string, init: RequestInit = {}): Promise<T> {
  const send = async (token: string | null) => fetch(`${apiBaseUrl}${path}`, {
    ...init,
    credentials: 'include',
    headers: {
      Accept: 'application/json',
      ...(init.body && !(init.body instanceof FormData) ? { 'Content-Type': 'application/json' } : {}),
      ...(token ? { Authorization: `Bearer ${token}` } : {}),
      ...(path.startsWith('/api/auth/') ? { 'X-Fookbase-Auth-Transport': 'cookie:zola-light' } : {}),
      ...init.headers,
    },
  })
  let response: Response
  try {
    response = await send(getSession()?.accessToken ?? null)
    if (response.status === 401 && !path.startsWith('/api/auth/')) {
      const nextSession = await refreshAuthSession()
      if (nextSession) response = await send(nextSession.accessToken)
    }
  } catch (error) {
    if (init.signal?.aborted) throw error
    if (error instanceof ApiError) throw error
    throw new ApiError('Không thể kết nối tới máy chủ.', 0)
  }
  if (!response.ok) {
    const body = await response.json().catch(() => null) as { error?: { message?: string }; detail?: string; title?: string } | null
    throw new ApiError(body?.error?.message ?? body?.detail ?? body?.title ?? 'Yêu cầu không thành công.', response.status)
  }
  if (response.status === 204) return undefined as T
  const body = await response.json()
  return (body?.success === true && typeof body.requestId === 'string' && 'data' in body ? body.data : body) as T
}

export const authApi = {
  providers: () => request<ExternalProviders>('/api/auth/providers'),
  login: (identifier: string, password: string) => request<AuthSession | TwoFactorChallenge>('/api/auth/login', {
    method: 'POST', body: JSON.stringify({ identifier, password }),
  }),
  completeGoogle: (code: string, registration?: { dateOfBirth: string; gender: string }) => request<GoogleLoginResponse>('/api/auth/google/exchange', {
    method: 'POST', body: JSON.stringify({ code, client: 'zola-light', ...registration }),
  }),
  linkGoogle: (code: string, password: string) => request<GoogleLoginResponse>('/api/auth/google/link', {
    method: 'POST', body: JSON.stringify({ code, password, client: 'zola-light' }),
  }),
  verifyTwoFactor: (challenge: string, code: string) => request<AuthSession>('/api/auth/2fa/verify', {
    method: 'POST', body: JSON.stringify({ challenge, code }),
  }),
  logout: (refreshToken?: string) => request<void>('/api/auth/logout', {
    method: 'POST', body: JSON.stringify(refreshToken ? { refreshToken } : {}),
  }),
}

export interface MessageAttachment { mediaId: string; sortOrder: number }
export interface MessageReaction { userId: string; type: string }
export interface MessageReplyPreview { id: string; senderUserId: string; content: string | null; type: string; isDeleted: boolean }
export interface MessageStoryReference {
  storyId: string
  isAvailable: boolean
  caption: string | null
  mediaType: 'image' | 'video' | null
}
export interface Message {
  id: string
  conversationId: string
  senderUserId: string
  content: string | null
  createdAtUtc: string
  readAtUtc: string | null
  type: 'text' | 'media'
  replyToMessageId: string | null
  replyTo: MessageReplyPreview | null
  editedAtUtc: string | null
  deletedAtUtc: string | null
  attachments: MessageAttachment[]
  reactions: MessageReaction[]
  story: MessageStoryReference | null
}
export interface Participant {
  userId: string
  role: 'owner' | 'admin' | 'member'
  joinedAtUtc: string
  leftAtUtc: string | null
  lastReadMessageId: string | null
  lastReadAtUtc: string | null
  lastDeliveredMessageId: string | null
  nickname: string | null
}
export interface Conversation {
  id: string
  participantUserId: string | null
  createdAtUtc: string
  lastMessageAtUtc: string
  lastMessage: Message | null
  unreadCount: number
  type: 'direct' | 'group'
  title: string | null
  photoMediaId: string | null
  participants: Participant[]
  isMuted: boolean
  isArchived: boolean
}
export interface PagedResponse<T> { items: T[]; offset: number; limit: number; total: number }
export interface UserProfile { userId: string; displayName: string; avatarUrl: string }

const query = (parameters: Record<string, string | undefined>) => new URLSearchParams(
  Object.entries(parameters).filter((entry): entry is [string, string] => entry[1] !== undefined),
).toString()

export const searchApi = {
  profiles: (value: string) => request<{ items: UserProfile[] }>(`/api/search/profiles?${query({ query: value, offset: '0', limit: '10' })}`),
}

export const messengerApi = {
  conversations: ({ offset = 0, includeArchived, search, signal }: { offset?: number; includeArchived?: boolean; search?: string; signal?: AbortSignal } = {}) => request<PagedResponse<Conversation>>(
    `/api/messages/conversations?${query({ offset: String(offset), limit: '30', includeArchived: includeArchived ? 'true' : undefined, q: search })}`,
    { signal },
  ),
  conversation: (id: string) => request<Conversation>(`/api/messages/conversations/${id}`),
  direct: (userId: string) => request<Conversation>('/api/messages/conversations/direct', {
    method: 'POST', body: JSON.stringify({ userId }),
  }),
  group: (title: string, participantUserIds: string[], photoMediaId?: string) => request<Conversation>('/api/messages/conversations/group', {
    method: 'POST', body: JSON.stringify({ title, participantUserIds, photoMediaId }),
  }),
  updateConversation: (id: string, value: object) => request<Conversation>(`/api/messages/conversations/${id}`, {
    method: 'PATCH', body: JSON.stringify(value),
  }),
  messages: (id: string, offset = 0) => request<PagedResponse<Message>>(`/api/messages/conversations/${id}/messages?${query({ offset: String(offset), limit: '50' })}`),
  searchMessages: (id: string, value: string) => request<Message[]>(`/api/messages/conversations/${id}/search?${query({ q: value })}`),
  send: (id: string, content: string, mediaIds: string[], replyToMessageId?: string) => request<Message>(`/api/messages/conversations/${id}/messages`, {
    method: 'POST', body: JSON.stringify({ content: content || null, mediaIds, replyToMessageId }),
  }),
  read: (id: string, lastReadMessageId: string) => request<void>(`/api/messages/conversations/${id}/read`, {
    method: 'POST', body: JSON.stringify({ lastReadMessageId }),
  }),
  edit: (id: string, content: string) => request<Message>(`/api/messages/${id}`, { method: 'PATCH', body: JSON.stringify({ content }) }),
  unsend: (id: string) => request<void>(`/api/messages/${id}`, { method: 'DELETE' }),
  react: (id: string, type: string) => request<MessageReaction>(`/api/messages/${id}/reactions`, { method: 'POST', body: JSON.stringify({ type }) }),
  removeReaction: (id: string) => request<void>(`/api/messages/${id}/reactions`, { method: 'DELETE' }),
  addParticipants: (id: string, userIds: string[]) => request<Conversation>(`/api/messages/conversations/${id}/participants`, { method: 'POST', body: JSON.stringify({ userIds }) }),
  removeParticipant: (id: string, userId: string) => request<void>(`/api/messages/conversations/${id}/participants/${userId}`, { method: 'DELETE' }),
  changeRole: (id: string, userId: string, role: string) => request<void>(`/api/messages/conversations/${id}/participants/${userId}/role`, { method: 'PATCH', body: JSON.stringify({ role }) }),
  leave: (id: string) => request<void>(`/api/messages/conversations/${id}/leave`, { method: 'POST' }),
  transferOwnership: (id: string, userId: string) => request<void>(`/api/messages/conversations/${id}/transfer-ownership`, { method: 'POST', body: JSON.stringify({ userId }) }),
  currentUser: () => request<UserProfile>('/api/user-profiles/me'),
  user: (userId: string) => request<UserProfile>(`/api/user-profiles/${userId}`),
  upload: async (file: File) => {
    const intent = await request<{ mediaId: string; uploadUrl: string; uploadMethod: 'POST'; uploadParameters: Record<string, string>; completionToken?: string }>('/api/media/uploads', {
      method: 'POST', body: JSON.stringify({ contentType: file.type, sizeBytes: file.size }),
    })
    const body = new FormData()
    for (const [name, value] of Object.entries(intent.uploadParameters)) body.append(name, value)
    body.append('file', file)
    const upload = await fetch(intent.uploadUrl, { method: intent.uploadMethod, body })
    if (!upload.ok) throw new ApiError('Không thể tải media lên.', upload.status)
    await request(`/api/media/${intent.mediaId}/complete`, {
      method: 'POST',
      headers: intent.completionToken ? { 'X-Media-Upload-Token': intent.completionToken } : undefined,
    })
    return intent.mediaId
  },
  mediaAccess: (mediaId: string) => request<{ url: string; mediaType?: string }>(`/api/messages/media/${mediaId}/read-url`),
  mediaUrl: (mediaId: string) => request<{ url: string }>(`/api/messages/media/${mediaId}/read-url`).then((result) => result.url),
}
