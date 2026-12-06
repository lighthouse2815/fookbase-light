import { useEffect, useRef, useState } from 'react'

export interface PostAttachment {
  file: File
  previewUrl: string
}

export function usePostAttachments() {
  const [attachments, setAttachments] = useState<PostAttachment[]>([])
  const previewUrls = useRef(new Set<string>())

  useEffect(() => {
    const urls = previewUrls.current
    return () => urls.forEach((url) => URL.revokeObjectURL(url))
  }, [])

  const addAttachments = (files: readonly File[]) => {
    const next = files.map((file) => {
      const previewUrl = URL.createObjectURL(file)
      previewUrls.current.add(previewUrl)
      return { file, previewUrl }
    })
    setAttachments((current) => [...current, ...next])
  }

  const removeAttachment = ({ previewUrl }: PostAttachment) => {
    URL.revokeObjectURL(previewUrl)
    previewUrls.current.delete(previewUrl)
    setAttachments((current) => current.filter((attachment) => attachment.previewUrl !== previewUrl))
  }

  const clearAttachments = () => {
    previewUrls.current.forEach((url) => URL.revokeObjectURL(url))
    previewUrls.current.clear()
    setAttachments([])
  }

  return { attachments, addAttachments, removeAttachment, clearAttachments }
}
