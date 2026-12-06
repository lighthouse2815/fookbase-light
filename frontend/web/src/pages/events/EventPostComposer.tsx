import { useRef, useState, type FormEvent } from 'react'
import { useQueryClient } from '@tanstack/react-query'
import { eventsApi } from '../../api/events'
import { mediaApi } from '../../api/media'
import { useAuth } from '../../auth/useAuth'
import { showToast } from '../../shared/toastState'
import EventIcon from './EventIcon'

export default function EventPostComposer({ eventId }: { eventId: string }) {
  const { session } = useAuth()
  const cache = useQueryClient()
  const [content, setContent] = useState('')
  const [files, setFiles] = useState<File[]>([])
  const [saving, setSaving] = useState(false)
  const [progress, setProgress] = useState<number | null>(null)
  const [error, setError] = useState<string | null>(null)
  const inFlight = useRef(false)
  const uploaded = useRef(new Map<File, string>())
  const input = useRef<HTMLInputElement>(null)

  const selectFiles = (selected: FileList | null) => {
    const next = [...files, ...Array.from(selected ?? [])]
    if (next.length > 10) { setError('Mỗi bài thảo luận được đính kèm tối đa 10 tệp.'); return }
    const invalid = next.find((file) => !['image/jpeg', 'image/png', 'image/webp', 'video/mp4', 'video/webm'].includes(file.type) || !file.size || file.size > (file.type.startsWith('video/') ? 500 : 20) * 1024 * 1024)
    if (invalid) { setError(`${invalid.name}: chọn ảnh JPG/PNG/WebP tối đa 20 MB hoặc video MP4/WebM tối đa 500 MB, tệp không được rỗng.`); return }
    setError(null)
    setFiles(next)
  }
  const submit = async (form: FormEvent<HTMLFormElement>) => {
    form.preventDefault()
    if (inFlight.current || (!content.trim() && !files.length)) return
    inFlight.current = true
    setSaving(true)
    setError(null)
    try {
      const mediaIds: string[] = []
      for (const [index, file] of files.entries()) {
        let id = uploaded.current.get(file)
        if (!id) {
          setProgress(Math.round(index / files.length * 100))
          id = await mediaApi.uploadFile(file, (value) => setProgress(Math.round((index + value / 100) / files.length * 100)))
          uploaded.current.set(file, id)
        }
        mediaIds.push(id)
      }
      setProgress(null)
      await eventsApi.createPost(eventId, content.trim(), mediaIds)
      setContent('')
      setFiles([])
      uploaded.current.clear()
      showToast('Đã đăng bài thảo luận.', 'success')
      await cache.invalidateQueries({ queryKey: ['events', session?.user.id, 'posts', eventId] })
    } catch (reason) {
      setError(reason instanceof Error ? reason.message : 'Không thể đăng bài. Vui lòng thử lại.')
    } finally {
      inFlight.current = false
      setSaving(false)
      setProgress(null)
    }
  }

  return <form onSubmit={submit} className="event-discussion-composer">
    <fieldset disabled={saving} className="min-w-0 border-0 p-0">
      <label className="sr-only" htmlFor="event-discussion-content">Nội dung thảo luận</label>
      <textarea id="event-discussion-content" value={content} onChange={(change) => setContent(change.target.value)} maxLength={10000} rows={3} placeholder="Chia sẻ điều gì đó với người tham gia…" />
      {!!files.length && <ul className="event-discussion-files">{files.map((file, index) => <li key={`${index}:${file.name}`}><EventIcon name="image" /><span>{file.name}</span><button type="button" aria-label={`Bỏ tệp ${file.name}`} onClick={() => { uploaded.current.delete(file); setFiles((current) => current.filter((_, fileIndex) => fileIndex !== index)) }}>×</button></li>)}</ul>}
      <input ref={input} type="file" multiple accept="image/jpeg,image/png,image/webp,video/mp4,video/webm" className="sr-only" tabIndex={-1} aria-label="Chọn tệp đính kèm thảo luận" onChange={(change) => { selectFiles(change.target.files); change.target.value = '' }} />
      <div className="event-discussion-composer-actions"><button type="button" className="event-button" onClick={() => input.current?.click()}><EventIcon name="image" />Ảnh / video</button><span>{content.length.toLocaleString('vi-VN')}/10.000</span><button type="submit" className="event-button event-button-primary" disabled={saving || (!content.trim() && !files.length)}>{saving ? progress !== null ? `Đang tải ${progress}%…` : 'Đang đăng…' : 'Đăng bài'}</button></div>
    </fieldset>
    {error && <p role="alert" className="mt-3 text-sm text-danger">{error}</p>}
    {progress !== null && <progress className="mt-3 w-full accent-primary" value={progress} max={100} aria-label="Tiến trình tải tệp đính kèm" />}
  </form>
}
