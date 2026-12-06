import { apiRequest } from './client'

export interface UploadIntent {
  mediaId: string
  uploadUrl: string
  uploadMethod: 'POST'
  uploadParameters: Record<string, string>
  expiresAtUtc: string
  completionToken?: string
}

export interface Media {
  id: string
  ownerUserId: string
  mediaType: string
  status: string
  contentType: string
  sizeBytes: number
  createdAtUtc: string
  deletedAtUtc: string | null
  durationMs: number | null
  width: number | null
  height: number | null
  hasProcessedVideo: boolean
}

export const mediaApi = {
  createUpload: (file: File) =>
    apiRequest<UploadIntent>('/api/media/uploads', {
      method: 'POST',
      body: JSON.stringify({
        contentType: file.type || 'application/octet-stream',
        sizeBytes: file.size,
      }),
    }),
  complete: (mediaId: string, completionToken?: string) =>
    apiRequest<Media>(`/api/media/${mediaId}/complete`, {
      method: 'POST',
      headers: completionToken ? { 'X-Media-Upload-Token': completionToken } : undefined,
    }),
  getMetadata: (mediaId: string, signal?: AbortSignal) => apiRequest<Media>(`/api/media/${mediaId}`, { signal }),
  delete: (mediaId: string) => apiRequest<void>(`/api/media/${mediaId}`, { method: 'DELETE' }),
  uploadFile: async (file: File, onProgress?: (progress: number) => void) => {
    let media = await mediaApi.uploadFileWithMetadata(file, onProgress)
    if (media.status === 'Processing') {
      const timeout = AbortSignal.timeout(180_000)
      try {
        while (media.status === 'Processing') {
          await new Promise<void>((resolve) => window.setTimeout(resolve, 2_000))
          timeout.throwIfAborted()
          media = await mediaApi.getMetadata(media.id, timeout)
        }
      } catch (error) {
        if (timeout.aborted) throw new Error(`Xử lý tệp ${file.name} quá lâu. Vui lòng thử lại.`)
        throw error
      }
    }
    if (media.status !== 'Ready') throw new Error(`Không thể xử lý tệp ${file.name}. Hãy chọn tệp khác.`)
    return media.id
  },
  uploadFileWithMetadata: async (file: File, onProgress?: (progress: number) => void) => {
    const uploadIntent = await mediaApi.createUpload(file)
    await uploadToStorage(uploadIntent, file, onProgress)

    return mediaApi.complete(uploadIntent.mediaId, uploadIntent.completionToken)
  },
  uploadFiles: async (files: readonly File[], onProgress?: (progress: number) => void) => {
    const mediaIds: string[] = []
    for (const [index, file] of files.entries()) {
      const mediaId = await mediaApi.uploadFile(file, (fileProgress) => {
        onProgress?.(Math.round(((index + fileProgress / 100) / files.length) * 100))
      })
      mediaIds.push(mediaId)
    }
    return mediaIds
  },
  getReadUrl: (mediaId: string) => apiRequest<MediaReadUrl>(`/api/media/${mediaId}/access`),
  getPosterReadUrl: (mediaId: string) => apiRequest<MediaReadUrl>(`/api/media/${mediaId}/poster/access`),
}

export interface MediaReadUrl {
  mediaId: string
  url: string
  expiresAtUtc: string
  mediaType: string
  contentType: string
}

function uploadToStorage(
  uploadIntent: UploadIntent,
  file: File,
  onProgress?: (progress: number) => void,
) {
  return new Promise<void>((resolve, reject) => {
    const request = new XMLHttpRequest()
    request.open(uploadIntent.uploadMethod, uploadIntent.uploadUrl)
    request.upload.addEventListener('progress', (event) => {
      if (event.lengthComputable) onProgress?.(Math.round((event.loaded / event.total) * 100))
    })
    request.addEventListener('load', () => {
      if (request.status >= 200 && request.status < 300) {
        onProgress?.(100)
        resolve()
      } else {
        reject(new Error('Không thể tải tệp lên kho lưu trữ.'))
      }
    })
    request.addEventListener('error', () => reject(new Error('Không thể tải tệp lên kho lưu trữ.')))
    request.addEventListener('abort', () => reject(new Error('Tải tệp lên đã bị hủy.')))
    const body = new FormData()
    for (const [name, value] of Object.entries(uploadIntent.uploadParameters)) body.append(name, value)
    body.append('file', file)
    request.send(body)
  })
}
