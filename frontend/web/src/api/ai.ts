import { apiRequest } from './client'

export type AiChatRole = 'user' | 'assistant'

export interface AiUserSearchResult {
  userId: string
  displayName: string
  avatarUrl: string | null
}

export interface AiChatMessage {
  role: AiChatRole
  content: string
  users?: AiUserSearchResult[]
  imageUrl?: string
  posts?: AiPostSearchResult[]
}

export interface AiPostSearchResult {
  postId: string
  snippet: string
  authorName: string | null
  imageUrl: string
}

export interface AiChatResponse {
  content: string
  model: string
  users?: AiUserSearchResult[]
  posts?: AiPostSearchResult[]
}

export const aiApi = {
  chat: (message: string, history: AiChatMessage[], imageMediaId?: string) =>
    apiRequest<AiChatResponse>('/api/ai/chat', {
      method: 'POST',
      body: JSON.stringify({ message, imageMediaId, history: history.map(({ role, content }) => ({ role, content })) }),
    }),
}
