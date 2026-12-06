import { useEffect, useRef, useState, type FormEvent } from 'react'
import { useInfiniteQuery, useQuery, useQueryClient } from '@tanstack/react-query'
import { Link, useNavigate } from 'react-router-dom'
import { eventsApi, type EventDetails, type Event, type UpdateEventDetails } from '../../api/events'
import { ApiError } from '../../api/client'
import { groupsApi } from '../../api/groups'
import { mediaApi } from '../../api/media'
import { pagesApi } from '../../api/pages'
import { resolveProfileImageUrl, usersApi } from '../../api/users'
import { useAuth } from '../../auth/useAuth'
import { showToast } from '../../shared/toastState'
import EventAvatar from './EventAvatar'
import EventIcon from './EventIcon'
import './eventCreate.css'

type HostType = EventDetails['hostType']
type Cover = { file: File; previewUrl: string }
const hostTypes = [{ value: 'user', label: 'Cá nhân', icon: 'user' }, { value: 'group', label: 'Nhóm', icon: 'group' }, { value: 'page', label: 'Trang', icon: 'page' }] as const
const dateFormat = new Intl.DateTimeFormat('vi-VN', { weekday: 'long', day: 'numeric', month: 'long', year: 'numeric', hour: '2-digit', minute: '2-digit' })

function localDateTime(value: string | null | undefined) {
  if (!value) return ''
  const date = new Date(value)
  return new Date(date.getTime() - date.getTimezoneOffset() * 60000).toISOString().slice(0, 16)
}

export default function EventForm({ event }: { event?: Event }) {
  const navigate = useNavigate()
  const { session } = useAuth()
  const cache = useQueryClient()
  const fileInput = useRef<HTMLInputElement>(null)
  const errorRef = useRef<HTMLDivElement>(null)
  const submitting = useRef(false)
  const uploadedCover = useRef<{ file: File; mediaId: string } | null>(null)
  const [hostType, setHostType] = useState<HostType>('user')
  const [hostId, setHostId] = useState('')
  const [name, setName] = useState(event?.name ?? '')
  const [description, setDescription] = useState(event?.description ?? '')
  const [privacy, setPrivacy] = useState<EventDetails['privacy']>(event?.privacy ?? 'public')
  const [locationType, setLocationType] = useState<EventDetails['locationType']>(event?.locationType ?? 'physical')
  const [locationName, setLocationName] = useState(event?.locationName ?? '')
  const [address, setAddress] = useState(event?.address ?? '')
  const [onlineUrl, setOnlineUrl] = useState(event?.onlineUrl ?? '')
  const [startsAtUtc, setStartsAtUtc] = useState(localDateTime(event?.startsAtUtc))
  const [endsAtUtc, setEndsAtUtc] = useState(localDateTime(event?.endsAtUtc))
  const [cover, setCover] = useState<Cover | null>(null)
  const [removeExistingCover, setRemoveExistingCover] = useState(false)
  const coverUrl = cover?.previewUrl ?? (!removeExistingCover && event?.coverUrl ? resolveProfileImageUrl(event.coverUrl) : null)
  const [coverError, setCoverError] = useState<string | null>(null)
  const [uploadProgress, setUploadProgress] = useState<number | null>(null)
  const [error, setError] = useState<string | null>(null)
  const [saving, setSaving] = useState<'draft' | 'published' | null>(null)

  useEffect(() => () => { if (cover) URL.revokeObjectURL(cover.previewUrl) }, [cover])
  useEffect(() => { if (error) errorRef.current?.focus() }, [error])

  const profile = useQuery({ queryKey: ['event-create-profile', session?.user.id], queryFn: () => usersApi.getCurrent(), enabled: !event })
  const hosts = useInfiniteQuery({
    queryKey: ['event-create-hosts', session?.user.id, hostType],
    enabled: !event && hostType !== 'user',
    initialPageParam: undefined as string | undefined,
    queryFn: async ({ pageParam }) => {
      if (hostType === 'group') {
        const page = await groupsApi.getMine(pageParam)
        return { items: page.items.filter((group) => group.ownerUserId === session?.user.id || group.viewerRole === 'owner' || group.viewerRole === 'admin' || group.viewerRole === 'moderator').map((group) => ({ id: group.id, name: group.name, avatarUrl: group.coverUrl })), nextCursor: page.nextCursor }
      }
      const page = await pagesApi.mine(pageParam)
      return { items: page.items.filter((item) => item.viewerRole === 'owner' || item.viewerRole === 'admin' || item.viewerRole === 'editor').map((item) => ({ id: item.id, name: item.name, avatarUrl: item.avatarUrl })), nextCursor: page.nextCursor }
    },
    getNextPageParam: (page) => page.nextCursor ?? undefined,
  })
  const hostOptions = hosts.data?.pages.flatMap((page) => page.items) ?? []
  const selectedHost = event?.displayHost ?? (hostType === 'user'
    ? { name: profile.data?.displayName ?? 'Bạn', avatarUrl: profile.data?.avatarUrl }
    : hostOptions.find((host) => host.id === hostId))
  const timeZone = Intl.DateTimeFormat().resolvedOptions().timeZone
  const unchangedStart = event && startsAtUtc === localDateTime(event.startsAtUtc) ? event.startsAtUtc : undefined
  const unchangedEnd = event?.endsAtUtc && endsAtUtc === localDateTime(event.endsAtUtc) ? event.endsAtUtc : undefined
  const startDate = new Date(unchangedStart ?? startsAtUtc)
  const endDate = new Date(unchangedEnd ?? endsAtUtc)
  const previewDate = startsAtUtc && Number.isFinite(startDate.getTime()) ? dateFormat.format(startDate) : 'Chọn ngày và giờ bắt đầu'

  const selectCover = (file: File | undefined) => {
    if (!file) return
    if (!['image/jpeg', 'image/png', 'image/webp'].includes(file.type) || file.size === 0 || file.size > 20 * 1024 * 1024) {
      setCoverError('Chọn ảnh JPG, PNG hoặc WebP không quá 20 MB. Tệp ảnh không được rỗng.')
      return
    }
    setCoverError(null)
    setRemoveExistingCover(false)
    uploadedCover.current = null
    setCover({ file, previewUrl: URL.createObjectURL(file) })
  }
  const removeCover = () => { setCover(null); setRemoveExistingCover(true); setCoverError(null); uploadedCover.current = null }
  const submit = async (formEvent: FormEvent<HTMLFormElement>) => {
    formEvent.preventDefault()
    if (submitting.current) return
    setError(null)
    if (!name.trim()) { setError('Vui lòng nhập tên sự kiện.'); return }
    if (!Number.isFinite(startDate.getTime())) { setError('Vui lòng chọn thời gian bắt đầu hợp lệ.'); return }
    if (endsAtUtc && (!Number.isFinite(endDate.getTime()) || endDate <= startDate)) { setError('Thời gian kết thúc phải sau thời gian bắt đầu.'); return }
    if (!event && hostType !== 'user' && !selectedHost) { setError('Vui lòng chọn nhóm hoặc trang bạn có quyền tổ chức sự kiện.'); return }
    if (locationType === 'online') {
      try {
        const url = new URL(onlineUrl.trim())
        if (!['http:', 'https:'].includes(url.protocol)) throw new Error()
      } catch { setError('Liên kết sự kiện trực tuyến phải là URL http hoặc https hợp lệ.'); return }
    }
    const submitter = (formEvent.nativeEvent as SubmitEvent).submitter
    const status = submitter instanceof HTMLButtonElement && submitter.value === 'draft' ? 'draft' : 'published'
    submitting.current = true
    setSaving(status)
    try {
      let coverMediaId: string | undefined
      if (cover) {
        if (uploadedCover.current?.file === cover.file) coverMediaId = uploadedCover.current.mediaId
        else {
          setUploadProgress(0)
          coverMediaId = await mediaApi.uploadFile(cover.file, setUploadProgress)
          uploadedCover.current = { file: cover.file, mediaId: coverMediaId }
        }
      }
      setUploadProgress(null)
      const details: UpdateEventDetails = {
        name: name.trim(),
        description: description.trim() || undefined,
        privacy,
        locationType,
        locationName: locationType === 'physical' ? locationName.trim() || undefined : undefined,
        address: locationType === 'physical' ? address.trim() || undefined : undefined,
        onlineUrl: locationType === 'online' ? onlineUrl.trim() : undefined,
        startsAtUtc: unchangedStart ?? startDate.toISOString(),
        endsAtUtc: endsAtUtc ? unchangedEnd ?? endDate.toISOString() : undefined,
        coverMediaId,
      }
      const created = event
        ? await eventsApi.update(event.id, { ...details, removeCover: removeExistingCover && !cover })
        : await eventsApi.create({ ...details, hostType, hostId: hostType === 'user' ? undefined : hostId, status })
      cache.setQueryData(['events', session?.user.id, 'detail', created.id], created)
      void cache.invalidateQueries({ queryKey: ['events', session?.user.id] })
      showToast(event ? 'Đã lưu thay đổi sự kiện.' : status === 'draft' ? 'Đã lưu bản nháp sự kiện.' : 'Đã công bố sự kiện.', 'success')
      navigate(`/events/${created.id}`)
    } catch (reason) {
      setError(reason instanceof ApiError ? reason.message : reason instanceof Error ? reason.message : 'Không thể lưu sự kiện. Vui lòng thử lại.')
    } finally {
      submitting.current = false
      setSaving(null)
      setUploadProgress(null)
    }
  }

  return (
    <div className="event-create-page">
      <header className="event-create-heading">
        <Link to={event ? `/events/${event.id}` : "/events"} className="event-create-back"><EventIcon name="back" />Sự kiện</Link>
        <div className="event-create-title"><div><p className="event-create-eyebrow">{event ? 'Quản lý sự kiện' : 'Kết nối những điều bạn yêu thích'}</p><h1>{event ? 'Chỉnh sửa sự kiện' : 'Tạo sự kiện'}</h1><p>{event ? 'Cập nhật thông tin để mọi người luôn biết kế hoạch mới nhất.' : 'Một cuộc hẹn mới bắt đầu từ đây. Thêm thông tin và mời mọi người cùng tham gia.'}</p></div><span className="event-create-heading-icon"><EventIcon name="calendar" /></span></div>
      </header>
      <div className="event-create-layout">
        <form onSubmit={submit} className="event-create-form" aria-label={event ? "Chỉnh sửa sự kiện" : "Tạo sự kiện"}>
          {error && <div ref={errorRef} tabIndex={-1} role="alert" className="event-create-error">{error}</div>}
          <fieldset disabled={!!saving} className="event-create-fields">
            <section className="event-create-section event-create-cover-section" aria-labelledby="event-cover-title">
              <div className="event-create-section-heading"><div><h2 id="event-cover-title">Ảnh bìa sự kiện <span className="event-create-optional">Không bắt buộc</span></h2><p>Tạo ấn tượng đầu tiên bằng một bức ảnh thật đẹp.</p></div></div>
              <div className={`event-create-cover ${coverUrl ? 'has-image' : ''}`}>
                {coverUrl ? <img src={coverUrl} alt="Ảnh bìa sự kiện đã chọn" /> : <div className="event-create-cover-placeholder"><span><EventIcon name="image" /></span><strong>Mỗi cuộc hẹn có một câu chuyện</strong><p>Thêm ảnh để mọi người dễ nhận ra sự kiện của bạn.</p></div>}
                <button type="button" className="event-create-cover-button" onClick={() => fileInput.current?.click()}><EventIcon name={coverUrl ? 'image' : 'plus'} />{coverUrl ? 'Đổi ảnh bìa' : 'Thêm ảnh bìa'}</button>
                <input ref={fileInput} type="file" accept="image/jpeg,image/png,image/webp" className="sr-only" tabIndex={-1} aria-label="Chọn ảnh bìa sự kiện" onChange={(change) => { selectCover(change.target.files?.[0]); change.target.value = '' }} />
              </div>
              <div className="event-create-cover-note"><p>{cover ? cover.file.name : coverUrl ? 'Ảnh bìa hiện tại' : 'Ảnh ngang tỉ lệ khoảng 2:1 sẽ hiển thị đẹp nhất.'}<span>JPG, PNG, WebP · tối đa 20 MB</span></p>{(coverUrl || coverError) && <button type="button" onClick={removeCover}>{coverUrl ? 'Bỏ ảnh' : 'Bỏ qua'}</button>}</div>
              {coverError && <p role="alert" className="event-create-field-error">{coverError}</p>}
            </section>

            <section className="event-create-section" aria-labelledby="event-info-title">
              <div className="event-create-section-heading"><span className="event-create-step">01</span><div><h2 id="event-info-title">Thông tin cơ bản</h2><p>Cho mọi người biết điều gì đang chờ đón họ.</p></div></div>
              <label className="event-create-field">Tên sự kiện <span aria-hidden="true">*</span><input required maxLength={160} value={name} onChange={(change) => setName(change.target.value)} placeholder="Ví dụ: Hẹn nhau một buổi cà phê cuối tuần" /><small className="event-create-counter">{name.length}/160</small></label>
              <label className="event-create-field">Mô tả <span className="event-create-optional">Không bắt buộc</span><textarea maxLength={10000} rows={5} value={description} onChange={(change) => setDescription(change.target.value)} placeholder="Chia sẻ nội dung, lịch trình và những điều người tham gia cần chuẩn bị…" /><small className="event-create-counter">{description.length.toLocaleString('vi-VN')}/10.000</small></label>
            </section>

            <section className="event-create-section" aria-labelledby="event-host-title">
              <div className="event-create-section-heading"><span className="event-create-step">02</span><div><h2 id="event-host-title">Người tổ chức & quyền riêng tư</h2><p>Chọn người đứng tên và ai có thể xem sự kiện.</p></div></div>
              {!event && <fieldset className="event-create-choice-fieldset"><legend>Được tổ chức bởi</legend><div className="event-create-host-types">{hostTypes.map((type) => <label key={type.value} className={`event-create-host-type ${hostType === type.value ? 'is-selected' : ''}`}><input type="radio" name="hostType" value={type.value} checked={hostType === type.value} onChange={() => { setHostType(type.value); setHostId('') }} /><EventIcon name={type.icon} /><span>{type.label}</span></label>)}</div></fieldset>}
              {event || hostType === 'user' ? <div className="event-create-host-identity"><EventAvatar name={selectedHost?.name ?? 'Bạn'} avatarUrl={selectedHost?.avatarUrl} /><div><strong>{selectedHost?.name}</strong><p>{event ? 'Người tổ chức được giữ nguyên khi chỉnh sửa.' : 'Tổ chức bằng tài khoản cá nhân của bạn'}</p></div></div> : <div className="event-create-host-picker">
                <label className="event-create-field">{hostType === 'group' ? 'Nhóm tổ chức' : 'Trang tổ chức'} <span aria-hidden="true">*</span><select required value={hostId} disabled={hosts.isPending || !hostOptions.length} onChange={(change) => setHostId(change.target.value)}><option value="">{hosts.isPending ? 'Đang tải danh sách…' : hostType === 'group' ? 'Chọn nhóm bạn quản lý' : 'Chọn trang bạn quản lý'}</option>{hostOptions.map((host) => <option key={host.id} value={host.id}>{host.name}</option>)}</select></label>
                {hosts.isError && <p role="alert" className="event-create-field-error">Không thể tải danh sách. <button type="button" onClick={() => void (hosts.isFetchNextPageError ? hosts.fetchNextPage() : hosts.refetch())}>Thử lại</button></p>}
                {!hosts.isPending && !hosts.isError && !hostOptions.length && <p className="event-create-help">{hosts.hasNextPage ? 'Trang này chưa có lựa chọn phù hợp. Hãy tải thêm danh sách.' : `Bạn chưa có ${hostType === 'group' ? 'nhóm' : 'trang'} có quyền tổ chức sự kiện. Bạn có thể chọn Cá nhân.`}</p>}
                {hosts.hasNextPage && <button type="button" className="event-create-text-button" disabled={hosts.isFetchingNextPage} onClick={() => void hosts.fetchNextPage()}>{hosts.isFetchingNextPage ? 'Đang tải…' : `Xem thêm ${hostType === 'group' ? 'nhóm' : 'trang'}`}</button>}
              </div>}
              <fieldset className="event-create-choice-fieldset"><legend>Quyền riêng tư</legend><div className="event-create-privacy-options">
                <label className={`event-create-privacy ${privacy === 'public' ? 'is-selected' : ''}`}><input type="radio" name="privacy" value="public" checked={privacy === 'public'} onChange={() => setPrivacy('public')} /><EventIcon name="globe" /><span><strong>Công khai</strong><small>Mọi người có thể khám phá và xem sự kiện.</small></span></label>
                <label className={`event-create-privacy ${privacy === 'private' ? 'is-selected' : ''}`}><input type="radio" name="privacy" value="private" checked={privacy === 'private'} onChange={() => setPrivacy('private')} /><EventIcon name="lock" /><span><strong>Riêng tư</strong><small>Dành cho người được mời và người có quyền tham gia.</small></span></label>
              </div></fieldset>
            </section>

            <section className="event-create-section" aria-labelledby="event-time-title">
              <div className="event-create-section-heading"><span className="event-create-step">03</span><div><h2 id="event-time-title">Thời gian diễn ra</h2><p>Hãy chọn thời điểm thuận tiện để gặp gỡ.</p></div></div>
              <div className="event-create-two-columns"><label className="event-create-field">Bắt đầu <span aria-hidden="true">*</span><input required type="datetime-local" value={startsAtUtc} onChange={(change) => setStartsAtUtc(change.target.value)} /></label><label className="event-create-field">Kết thúc <span className="event-create-optional">Không bắt buộc</span><input type="datetime-local" min={startsAtUtc || undefined} value={endsAtUtc} onChange={(change) => setEndsAtUtc(change.target.value)} /></label></div>
              <p className="event-create-help">Thời gian theo múi giờ trên thiết bị của bạn ({timeZone}).</p>
            </section>

            <section className="event-create-section" aria-labelledby="event-location-title">
              <div className="event-create-section-heading"><span className="event-create-step">04</span><div><h2 id="event-location-title">Địa điểm & hình thức</h2><p>Gặp nhau trực tiếp hay kết nối từ bất kỳ đâu.</p></div></div>
              <fieldset className="event-create-choice-fieldset"><legend className="sr-only">Hình thức sự kiện</legend><div className="event-create-location-types">{([{ value: 'physical', label: 'Trực tiếp', icon: 'pin' }, { value: 'online', label: 'Trực tuyến', icon: 'globe' }] as const).map((type) => <label key={type.value} className={`event-create-host-type ${locationType === type.value ? 'is-selected' : ''}`}><input type="radio" name="locationType" value={type.value} checked={locationType === type.value} onChange={() => setLocationType(type.value)} /><EventIcon name={type.icon} /><span>{type.label}</span></label>)}</div></fieldset>
              {locationType === 'physical' ? <>
                <label className="event-create-field">Tên địa điểm <span className="event-create-optional">Không bắt buộc</span><input value={locationName} onChange={(change) => setLocationName(change.target.value)} placeholder="Ví dụ: Không gian làm việc chung, quán cà phê…" /></label>
                <label className="event-create-field">Địa chỉ chi tiết <span className="event-create-optional">Không bắt buộc</span><input value={address} onChange={(change) => setAddress(change.target.value)} placeholder="Số nhà, đường, phường/xã, tỉnh/thành phố" /></label>
                <p className="event-create-help">Bạn có thể bổ sung địa điểm sau nếu chưa chốt được nơi gặp gỡ.</p>
              </> : <label className="event-create-field">Liên kết tham gia <span aria-hidden="true">*</span><input type="url" required pattern="https?://.+" title="Liên kết phải bắt đầu bằng http:// hoặc https://" value={onlineUrl} onChange={(change) => setOnlineUrl(change.target.value)} onBlur={() => setOnlineUrl(onlineUrl.trim())} placeholder="https://meet.google.com/…" /><small>Thêm liên kết cuộc họp hoặc trang phát trực tiếp.</small></label>}
            </section>
          </fieldset>
          <footer className="event-create-actions">
            <p role="status">{uploadProgress !== null ? `Đang tải ảnh bìa… ${uploadProgress}%` : saving ? 'Đang lưu sự kiện…' : event ? 'Kiểm tra lại thông tin trước khi lưu' : 'Sẵn sàng cho cuộc hẹn mới?'}<span>{saving ? 'Vui lòng giữ trang này mở cho đến khi hoàn tất.' : event ? 'Thay đổi thời gian hoặc địa điểm sẽ được thông báo đến người đã phản hồi.' : 'Bạn có thể lưu nháp và công bố khi mọi thứ đã sẵn sàng.'}</span></p>
            {uploadProgress !== null && <progress value={uploadProgress} max={100} aria-label="Tiến trình tải ảnh bìa" />}
            <div><button type="button" className="event-create-cancel" disabled={!!saving} onClick={() => navigate(event ? `/events/${event.id}` : '/events')}>Hủy</button>{!event && <button type="submit" name="status" value="draft" className="event-create-draft" disabled={!!saving}>{saving === 'draft' ? 'Đang lưu…' : 'Lưu bản nháp'}</button>}<button type="submit" name="status" value="published" className="event-create-publish" disabled={!!saving}><EventIcon name="plus" />{event ? saving ? 'Đang lưu…' : 'Lưu thay đổi' : saving === 'published' ? 'Đang công bố…' : 'Công bố sự kiện'}</button></div>
          </footer>
        </form>

        <aside className="event-create-preview" aria-label="Xem trước sự kiện">
          <div className="event-create-preview-heading"><span className="event-create-eyebrow">Xem trước</span><span>Cập nhật khi bạn nhập</span></div>
          <article className="event-create-preview-card">
            <div className="event-create-preview-cover">{coverUrl ? <img src={coverUrl} alt="" /> : <EventIcon name="calendar" />}<span><EventIcon name={privacy === 'public' ? 'globe' : 'lock'} />{privacy === 'public' ? 'Công khai' : 'Riêng tư'}</span></div>
            <div className="event-create-preview-body">
              <p className="event-create-preview-date">{previewDate}</p>
              <h2>{name.trim() || 'Tên sự kiện của bạn'}</h2>
              <div className="event-create-preview-host"><EventAvatar name={selectedHost?.name ?? 'Người tổ chức'} avatarUrl={selectedHost?.avatarUrl} /><span>Được tổ chức bởi<strong>{selectedHost?.name ?? `Chọn ${hostType === 'group' ? 'nhóm' : 'trang'} tổ chức`}</strong></span></div>
              <div className="event-create-preview-location"><EventIcon name={locationType === 'online' ? 'globe' : 'pin'} /><div><strong>{locationType === 'online' ? 'Sự kiện trực tuyến' : locationName.trim() || 'Địa điểm sẽ được cập nhật'}</strong><p>{locationType === 'online' ? onlineUrl.trim() || 'Thêm liên kết tham gia' : address.trim() || 'Bạn có thể thêm địa chỉ chi tiết'}</p></div></div>
              {endsAtUtc && Number.isFinite(endDate.getTime()) && <p className="event-create-preview-end">Kết thúc: {dateFormat.format(endDate)}</p>}
              {description.trim() && <p className="event-create-preview-description">{description.trim()}</p>}
            </div>
          </article>
          <div className="event-create-preview-tip"><EventIcon name="check" /><p>Kiểm tra lại thời gian, địa điểm và quyền riêng tư trước khi công bố. Bản nháp chỉ hiển thị với người có quyền quản lý sự kiện.</p></div>
        </aside>
      </div>
    </div>
  )
}
