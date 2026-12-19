import { apiRequest } from './client'
import type { UserProfile } from './users'

export interface MessageReaction {
  userId: string
  type: string
  createdAtUtc: string
}

export interface MessageReplyPreview {
  messageId: string
  senderUserId: string
  content: string | null
  type: 'text' | 'media'
  isDeleted: boolean
}

export interface MessageStoryReference {
  storyId: string
  authorUserId: string | null
  mediaType: 'image' | 'video' | null
  caption: string | null
  isAvailable: boolean
}

export interface Message {
  id: string
  conversationId: string
  senderUserId: string
  content: string | null
  createdAtUtc: string
  readAtUtc: string | null
  replyToMessageId?: string | null
  replyTo?: MessageReplyPreview | null
  editedAtUtc?: string | null
  deletedAtUtc?: string | null
  attachments?: { url: string; sortOrder: number; mediaType: 'image' | 'video' }[]
  reactions?: MessageReaction[]
  story?: MessageStoryReference | null
}

export type ConversationProfile = Pick<UserProfile, 'userId' | 'displayName' | 'avatarUrl'>

export interface Conversation {
  id: string
  participantUserId: string | null
  participantProfile?: ConversationProfile | null
  createdAtUtc: string
  lastMessageAtUtc: string
  lastMessage: Message | null
  unreadCount: number
  type: 'direct' | 'group'
  title: string | null
}

export interface PagedResponse<T> {
  items: T[]
  offset: number
  limit: number
  total: number
}

export interface IncomingMessage {
  conversation: Conversation
  message: Message
}

export const messagesApi = {
  getConversations: (limit = 30, offset = 0) =>
    apiRequest<PagedResponse<Conversation>>(
      `/api/messages/conversations?${new URLSearchParams({ offset: String(offset), limit: String(limit) })}`,
    ),
  getUnreadNotifications: (offset = 0, limit = 100) =>
    apiRequest<PagedResponse<IncomingMessage>>(
      `/api/messages/notifications?${new URLSearchParams({ offset: String(offset), limit: String(limit) })}`,
    ),
  getMessages: (conversationId: string, offset = 0, limit = 50) =>
    apiRequest<PagedResponse<Message>>(
      `/api/messages/conversations/${conversationId}/messages?${new URLSearchParams({ offset: String(offset), limit: String(limit) })}`,
    ),
  markConversationRead: (conversationId: string, lastReadMessageId: string) =>
    apiRequest<void>(`/api/messages/conversations/${conversationId}/read`, {
      method: 'POST',
      body: JSON.stringify({ lastReadMessageId }),
    }),
  sendMessage: (conversationId: string, content: string, mediaIds: string[] = [], replyToMessageId?: string) =>
    apiRequest<Message>(`/api/messages/conversations/${conversationId}/messages`, {
      method: 'POST',
      body: JSON.stringify({ content: content || null, mediaIds, replyToMessageId }),
    }),
  editMessage: (messageId: string, content: string) =>
    apiRequest<Message>(`/api/messages/${messageId}`, {
      method: 'PATCH',
      body: JSON.stringify({ content }),
    }),
  unsendMessage: (messageId: string) =>
    apiRequest<void>(`/api/messages/${messageId}`, { method: 'DELETE' }),
  react: (messageId: string, type: string) =>
    apiRequest<MessageReaction>(`/api/messages/${messageId}/reactions`, {
      method: 'POST',
      body: JSON.stringify({ type }),
    }),
  removeReaction: (messageId: string) =>
    apiRequest<void>(`/api/messages/${messageId}/reactions`, { method: 'DELETE' }),
  searchMessages: (conversationId: string, query: string) =>
    apiRequest<Message[]>(
      `/api/messages/conversations/${conversationId}/search?${new URLSearchParams({ q: query })}`,
    ),
}
