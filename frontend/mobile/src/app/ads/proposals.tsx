import { useRef, useState } from 'react'
import { useInfiniteQuery, useMutation, useQueryClient } from '@tanstack/react-query'
import { adsApi } from '../../api/ads'
import { pickMedia, uploadMedia, type PickedMedia } from '../../api/media'
import { useAuth } from '../../auth/AuthProvider'
import { PickedMediaPreview } from '../../components/PickedMediaPreview'
import { AppHeader, Button, Card, ErrorNotice, Field, Label, Loading, Screen } from '../../components/ui'

const statuses = { pending: 'Chờ duyệt', approved: 'Đã duyệt', rejected: 'Đã từ chối' }
const formats = ['image/jpeg', 'image/png', 'image/webp']

export default function AdProposals() {
  const { session } = useAuth()
  const cache = useQueryClient()
  const key = ['ad-proposals', session?.user.id]
  const [sponsorName, setSponsorName] = useState('')
  const [altText, setAltText] = useState('')
  const [targetUrl, setTargetUrl] = useState('')
  const [image, setImage] = useState<(PickedMedia & { mediaId?: string }) | null>(null)
  const [error, setError] = useState<unknown>(null)
  const [picking, setPicking] = useState(false)
  const busy = useRef(false)
  const proposals = useInfiniteQuery({
    queryKey: key,
    initialPageParam: 0,
    queryFn: ({ pageParam, signal }) => adsApi.proposals(pageParam, signal),
    getNextPageParam: page => page.items.length && page.offset + page.items.length < page.total
      ? page.offset + page.items.length : undefined,
  })
  const submit = useMutation({
    mutationFn: async () => {
      let url: URL | null = null
      try { url = new URL(targetUrl.trim()) } catch { /* Invalid input is handled below. */ }
      if (!image || !sponsorName.trim() || !altText.trim() || url?.protocol !== 'https:' || url.username || url.password) {
        throw new Error('Nhập tên nhà tài trợ, mô tả, liên kết HTTPS và chọn ảnh banner.')
      }
      const mediaId = image.mediaId ?? await uploadMedia(image)
      setImage({ ...image, mediaId })
      return adsApi.submit({ sponsorName: sponsorName.trim(), altText: altText.trim(), targetUrl: targetUrl.trim(), mediaId })
    },
    onSuccess: async () => {
      setSponsorName('')
      setAltText('')
      setTargetUrl('')
      setImage(null)
      await cache.invalidateQueries({ queryKey: key })
    },
    onSettled: () => { busy.current = false },
  })

  const chooseImage = async () => {
    if (busy.current) return
    busy.current = true
    setPicking(true)
    setError(null)
    submit.reset()
    try {
      const file = await pickMedia(['images'])
      if (!file) return
      if (!formats.includes(file.mimeType)) throw new Error('Chọn ảnh JPG, PNG hoặc WebP.')
      setImage(file)
    } catch (failure) {
      setError(failure)
    } finally {
      setPicking(false)
      busy.current = false
    }
  }

  const items = proposals.data?.pages.flatMap(page => page.items) ?? []
  return <Screen>
    <AppHeader title="Đề xuất quảng cáo" />
    <Card>
      <Label title>Gửi đề xuất mới</Label>
      <Field label="Tên nhà tài trợ" value={sponsorName} onChangeText={setSponsorName} maxLength={120} editable={!submit.isPending} />
      <Field label="Mô tả ảnh" value={altText} onChangeText={setAltText} maxLength={240} editable={!submit.isPending} multiline />
      <Field label="Liên kết đích" value={targetUrl} onChangeText={setTargetUrl} autoCapitalize="none" keyboardType="url" maxLength={2048} editable={!submit.isPending} />
      {image && <PickedMediaPreview key={image.uri} file={image} />}
      <Button title={image ? 'Đổi ảnh banner' : 'Chọn ảnh banner'} secondary disabled={picking || submit.isPending} onPress={() => void chooseImage()} />
      <Button title={submit.isPending ? 'Đang gửi…' : 'Gửi xét duyệt'} disabled={picking || submit.isPending || !image || !sponsorName.trim() || !altText.trim() || !targetUrl.trim()} onPress={() => {
        if (busy.current) return
        busy.current = true
        setError(null)
        submit.mutate()
      }} />
      {!!(error ?? submit.error) && <ErrorNotice error={error ?? submit.error} />}
      {submit.isSuccess && <Label>Đã gửi đề xuất để xét duyệt.</Label>}
    </Card>
    <Label title>Đề xuất của bạn</Label>
    {proposals.isPending && <Loading />}
    {proposals.error && <ErrorNotice error={proposals.error} retry={() => void proposals.refetch()} />}
    {proposals.isSuccess && items.length === 0 && <Label muted>Bạn chưa gửi đề xuất nào.</Label>}
    {items.map(proposal => <Card key={proposal.id}>
      <Label>{proposal.sponsorName}</Label>
      <Label muted>{statuses[proposal.status]} · {new Date(proposal.createdAtUtc).toLocaleDateString('vi-VN')}</Label>
      <Label>{proposal.altText}</Label>
      {!!proposal.rejectionReason && <Label>Lý do từ chối · {proposal.rejectionReason}</Label>}
    </Card>)}
    {proposals.hasNextPage && <Button title="Xem thêm" secondary disabled={proposals.isFetchingNextPage} onPress={() => void proposals.fetchNextPage()} />}
  </Screen>
}
