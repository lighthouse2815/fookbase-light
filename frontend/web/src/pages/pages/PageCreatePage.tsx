import { useEffect, useId, useRef, useState, type FormEvent } from 'react'
import { Link, useNavigate } from 'react-router-dom'
import { mediaApi } from '../../api/media'
import { pagesApi } from '../../api/pages'

const fieldClass = 'w-full rounded-lg border border-border bg-surface-2 px-3 py-2.5 text-sm text-text placeholder:text-text-light focus:border-primary focus:outline-none focus:ring-2 focus:ring-primary/25 disabled:opacity-60'
const imageTypes = ['image/jpeg', 'image/png', 'image/webp']
const maxImageSize = 20 * 1024 * 1024

type PageImage = { file: File; previewUrl: string }

function PageGlyph({ className }: { className: string }) {
  return (
    <svg viewBox="0 0 24 24" aria-hidden="true" className={className} fill="none" stroke="currentColor" strokeWidth="1.8" strokeLinecap="round" strokeLinejoin="round">
      <path d="M5 21V4m0 1c5-4 9 4 14 0v10c-5 4-9-4-14 0" />
    </svg>
  )
}

function PageImageField({ label, image, onChange }: {
  label: string
  image: PageImage | null
  onChange: (image: PageImage | null) => void
}) {
  const inputRef = useRef<HTMLInputElement>(null)
  const errorId = useId()
  const [error, setError] = useState('')

  useEffect(() => () => {
    if (image) URL.revokeObjectURL(image.previewUrl)
  }, [image])

  const selectImage = (input: HTMLInputElement) => {
    const file = input.files?.[0]
    const invalid = file && (!imageTypes.includes(file.type) || file.size === 0 || file.size > maxImageSize)
    const message = invalid ? 'Chọn ảnh JPG, PNG hoặc WebP không quá 20 MB. Tệp ảnh không được rỗng.' : ''
    input.setCustomValidity(message)
    setError(message)
    onChange(file && !invalid ? { file, previewUrl: URL.createObjectURL(file) } : null)
  }

  const removeImage = () => {
    const input = inputRef.current
    if (!input) return
    input.value = ''
    selectImage(input)
    input.focus()
  }

  return (
    <div className="min-w-0">
      <label className="flex flex-col gap-1.5 text-sm font-semibold text-text">
        {label}
        <input
          ref={inputRef}
          type="file"
          accept={imageTypes.join(',')}
          aria-invalid={error ? true : undefined}
          aria-describedby={error ? errorId : undefined}
          onChange={(event) => selectImage(event.currentTarget)}
          className={`${fieldClass} file:mr-3 file:cursor-pointer file:border-0 file:bg-transparent file:font-semibold file:text-primary-light`}
        />
      </label>
      {error && <p id={errorId} role="alert" className="mt-1.5 text-xs text-danger">{error}</p>}
      {(image || error) && <button type="button" onClick={removeImage} aria-label={`Bỏ ${label.toLowerCase()}`} className="mt-1.5 text-xs font-semibold text-text-muted underline hover:text-text">Bỏ ảnh</button>}
    </div>
  )
}

export default function PageCreatePage() {
  const navigate = useNavigate()
  const pendingSubmit = useRef<AbortController | null>(null)
  const uploadedImages = useRef(new WeakMap<File, string>())
  const [name, setName] = useState('')
  const [username, setUsername] = useState('')
  const [category, setCategory] = useState('')
  const [bio, setBio] = useState('')
  const [avatar, setAvatar] = useState<PageImage | null>(null)
  const [cover, setCover] = useState<PageImage | null>(null)
  const [saving, setSaving] = useState<'uploading' | 'creating' | null>(null)
  const [error, setError] = useState<string | null>(null)

  useEffect(() => () => pendingSubmit.current?.abort(), [])

  const uploadImage = async (image: PageImage | null) => {
    if (!image) return undefined
    const cachedId = uploadedImages.current.get(image.file)
    if (cachedId) return cachedId
    const mediaId = await mediaApi.uploadFile(image.file)
    uploadedImages.current.set(image.file, mediaId)
    return mediaId
  }

  const create = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault()
    if (pendingSubmit.current) return
    const request = new AbortController()
    pendingSubmit.current = request
    setSaving(avatar || cover ? 'uploading' : 'creating')
    setError(null)
    try {
      const avatarMediaId = await uploadImage(avatar)
      if (request.signal.aborted) return
      const coverMediaId = await uploadImage(cover)
      if (request.signal.aborted) return
      setSaving('creating')
      const page = await pagesApi.create({
        name: name.trim(),
        username: username.trim().toLowerCase(),
        category: category.trim(),
        bio: bio.trim() || null,
        avatarMediaId,
        coverMediaId,
      }, request.signal)
      if (!request.signal.aborted) navigate(`/pages/${encodeURIComponent(page.username)}`)
    } catch (requestError) {
      if (!request.signal.aborted) setError(requestError instanceof Error ? requestError.message : 'Không thể tạo Trang này.')
    } finally {
      pendingSubmit.current = null
      if (!request.signal.aborted) setSaving(null)
    }
  }

  return (
    <main className="mx-auto min-h-screen w-full max-w-[1120px] px-4 py-6 sm:px-7 lg:py-8">
      <Link to="/pages" className="inline-flex items-center gap-2 rounded-lg px-2 py-1.5 text-sm font-semibold text-text-muted hover:bg-surface-2 hover:text-text">
        <span aria-hidden="true">←</span> Quay lại Trang
      </Link>
      <header className="mb-6 mt-4 flex items-start gap-3">
        <span className="grid size-11 shrink-0 place-items-center rounded-xl bg-primary/15 text-primary-light"><PageGlyph className="size-6" /></span>
        <div>
          <h1 className="font-heading text-2xl font-extrabold text-text sm:text-3xl">Tạo Trang</h1>
          <p className="mt-1 text-sm text-text-muted">Trang mới sẽ ở trạng thái chưa xuất bản.</p>
        </div>
      </header>

      <div className="grid items-start gap-5 lg:grid-cols-[minmax(0,1fr)_minmax(0,1fr)]">
        <form onSubmit={create} className="overflow-hidden rounded-2xl border border-border bg-surface shadow-sm">
          <div className="border-b border-border px-5 py-4">
            <h2 className="font-heading text-lg font-bold text-text">Thông tin Trang</h2>
          </div>
          <fieldset disabled={saving !== null} className="flex min-w-0 flex-col gap-4 px-5 py-5">
            {error && <p role="alert" className="rounded-lg border border-danger/40 bg-danger/10 px-3 py-2 text-sm text-danger">{error}</p>}
            <label className="flex flex-col gap-1.5 text-sm font-semibold text-text">
              Tên Trang
              <input name="name" required maxLength={120} placeholder="Ví dụ: Góc đọc cuối tuần" value={name} onChange={(event) => setName(event.target.value)} className={fieldClass} />
            </label>
            <label className="flex flex-col gap-1.5 text-sm font-semibold text-text">
              Tên người dùng
              <input name="username" required minLength={3} maxLength={50} pattern="[a-zA-Z0-9._]+" autoCapitalize="none" spellCheck={false} aria-describedby="page-username-hint" placeholder="goc_doc_cuoi_tuan" value={username} onChange={(event) => setUsername(event.target.value)} className={fieldClass} />
              <span id="page-username-hint" className="text-xs font-normal text-text-muted">Từ 3 đến 50 ký tự, gồm chữ cái không dấu, số, dấu chấm hoặc gạch dưới.</span>
            </label>
            <label className="flex flex-col gap-1.5 text-sm font-semibold text-text">
              Danh mục
              <input name="category" required maxLength={80} placeholder="Ví dụ: Cộng đồng hoặc Giáo dục" value={category} onChange={(event) => setCategory(event.target.value)} className={fieldClass} />
            </label>
            <label className="flex flex-col gap-1.5 text-sm font-semibold text-text">
              <span>Giới thiệu <span className="font-normal text-text-muted">(không bắt buộc)</span></span>
              <textarea name="bio" maxLength={2000} rows={4} placeholder="Giới thiệu ngắn về Trang của bạn" value={bio} onChange={(event) => setBio(event.target.value)} className={`${fieldClass} resize-y`} />
              <span className="self-end text-xs font-normal tabular-nums text-text-muted">{bio.length}/2000</span>
            </label>
            <div role="group" aria-labelledby="page-images-label" className="flex flex-col gap-3 border-t border-border pt-4">
              <div>
                <h3 id="page-images-label" className="text-sm font-semibold text-text">Hình ảnh <span className="font-normal text-text-muted">(không bắt buộc)</span></h3>
                <p className="mt-1 text-xs text-text-muted">JPG, PNG hoặc WebP, tối đa 20 MB mỗi ảnh.</p>
              </div>
              <PageImageField label="Ảnh đại diện" image={avatar} onChange={setAvatar} />
              <PageImageField label="Ảnh bìa" image={cover} onChange={setCover} />
            </div>
          </fieldset>
          <div className="flex flex-wrap justify-end gap-2 border-t border-border px-5 py-4">
            <button type="button" disabled={saving === 'creating'} onClick={() => navigate('/pages')} className="rounded-lg bg-surface-2 px-4 py-2.5 text-sm font-semibold text-text hover:bg-surface-hover disabled:opacity-60">Hủy</button>
            <button type="submit" disabled={saving !== null || !name.trim() || !username.trim() || !category.trim()} className="rounded-lg bg-primary px-4 py-2.5 text-sm font-semibold text-white hover:bg-primary-hover disabled:cursor-not-allowed disabled:opacity-60">{saving === 'uploading' ? 'Đang tải ảnh…' : saving === 'creating' ? 'Đang tạo…' : 'Tạo Trang'}</button>
          </div>
        </form>

        <section aria-labelledby="page-preview-title" className="rounded-2xl border border-border bg-surface p-4 shadow-sm sm:p-5 lg:sticky lg:top-[calc(var(--app-header-height)+1rem)]">
          <h2 id="page-preview-title" className="mb-4 font-heading text-lg font-bold text-text">Xem trước</h2>
          <div className="overflow-hidden rounded-xl border border-border bg-bg">
            <div className="relative grid h-32 place-items-center overflow-hidden bg-linear-to-br from-primary/30 via-surface-2 to-primary/10 text-primary-light sm:h-40">
              {cover
                ? <img src={cover.previewUrl} alt="Ảnh bìa đã chọn" className="absolute inset-0 size-full object-cover" />
                : <PageGlyph className="size-10 opacity-65" />}
            </div>
            <div className="relative px-4 pb-5 pt-11 sm:px-5">
              <div className="absolute -top-8 left-4 grid size-16 place-items-center overflow-hidden rounded-full border-4 border-bg bg-primary text-lg font-bold text-white sm:left-5">
                {avatar
                  ? <img src={avatar.previewUrl} alt="Ảnh đại diện đã chọn" className="absolute inset-0 size-full object-cover" />
                  : <span aria-hidden="true">{name.trim() ? name.trim().slice(0, 2).toUpperCase() : <PageGlyph className="size-6" />}</span>}
              </div>
              <h3 className="wrap-break-word font-heading text-xl font-extrabold text-text">{name.trim() || 'Tên Trang của bạn'}</h3>
              {username.trim() && <p className="mt-1 wrap-break-word text-sm text-text-muted">@{username.trim().toLowerCase()}</p>}
              <p className="mt-2 wrap-break-word text-sm font-medium text-text-muted">{category.trim() || 'Danh mục'}</p>
              {bio.trim() && <p className="mt-3 whitespace-pre-wrap wrap-break-word border-t border-border pt-3 text-sm leading-6 text-text">{bio.trim()}</p>}
            </div>
          </div>
        </section>
      </div>
    </main>
  )
}
