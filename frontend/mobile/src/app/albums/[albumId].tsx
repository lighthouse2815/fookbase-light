import { useRef, useState } from 'react'
import { Alert, Modal, Pressable, View } from 'react-native'
import { Image } from 'expo-image'
import { useLocalSearchParams } from 'expo-router'
import { useInfiniteQuery, useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { albumsApi, type AlbumMedia } from '../../api/albums'
import { pickMedia, uploadMedia, type PickedMedia } from '../../api/media'
import { useAuth } from '../../auth/AuthProvider'
import { AppHeader, Button, Card, ErrorNotice, Field, Label, Loading, Screen, styles, useTheme } from '../../components/ui'
import { PickedMediaPreview } from '../../components/PickedMediaPreview'

function PhotoCard({ photo, albumId, canManage }: { photo: AlbumMedia; albumId: string; canManage: boolean }) {
  const { session } = useAuth()
  const cache = useQueryClient()
  const theme = useTheme()
  const [caption, setCaption] = useState<string | null>(null)
  const [expanded, setExpanded] = useState(false)
  const [failedUrl, setFailedUrl] = useState<string | null>(null)
  const photoQuery = useQuery({
    queryKey: ['album-photo', session?.user.id, albumId, photo.mediaId],
    queryFn: () => albumsApi.getPhoto(albumId, photo.mediaId),
    staleTime: 60_000,
  })
  const change = useMutation({ mutationFn: (work: () => Promise<unknown>) => work(), onSuccess: () => cache.invalidateQueries({ queryKey: ['albums'] }) })
  return <Card>
    {photoQuery.isPending && <Loading />}
    {photoQuery.error && <ErrorNotice error={photoQuery.error} retry={() => void photoQuery.refetch()} />}
    {photoQuery.data && failedUrl === photoQuery.data.url && <ErrorNotice error={new Error('Không tải được ảnh.')} retry={() => {
      setFailedUrl(null)
      void photoQuery.refetch()
    }} />}
    {photoQuery.data && failedUrl !== photoQuery.data.url && <Pressable accessibilityRole="button" accessibilityLabel="Mở ảnh" onPress={() => setExpanded(true)}>
      <Image source={photoQuery.data.url} style={{ height: 210, borderRadius: 10 }} contentFit="contain" cachePolicy="memory" onError={() => setFailedUrl(photoQuery.data.url)} />
    </Pressable>}
    {caption === null ? (!!photo.caption && <Label>{photo.caption}</Label>) : <Field label="Chú thích ảnh" value={caption} onChangeText={setCaption} editable={!change.isPending} multiline />}
    {canManage && <View style={styles.row}>
      {caption === null ? <Button title="Sửa chú thích" compact secondary disabled={change.isPending} onPress={() => setCaption(photo.caption ?? '')} /> : <>
        <Button title="Lưu chú thích" compact disabled={change.isPending} onPress={() => change.mutate(async () => {
          await albumsApi.updateCaption(albumId, photo.mediaId, caption.trim() || null)
          setCaption(null)
        })} />
        <Button title="Hủy" compact secondary disabled={change.isPending} onPress={() => setCaption(null)} />
      </>}
      <Button title="Bỏ ảnh khỏi album" compact danger disabled={change.isPending} onPress={() => Alert.alert('Bỏ ảnh khỏi album?', undefined, [
        { text: 'Hủy', style: 'cancel' },
        { text: 'Bỏ ảnh', style: 'destructive', onPress: () => change.mutate(() => albumsApi.removeMedia(albumId, photo.mediaId)) },
      ])} />
    </View>}
    {change.error && <ErrorNotice error={change.error} />}
    <Modal visible={expanded} animationType="fade" onRequestClose={() => setExpanded(false)}>
      <Screen scroll={false} style={{ backgroundColor: theme.bg }}>
        <Button title="Đóng ảnh" secondary onPress={() => setExpanded(false)} />
        {photoQuery.data && <Image source={photoQuery.data.url} style={{ flex: 1 }} contentFit="contain" cachePolicy="memory" />}
        {!!photo.caption && <Label>{photo.caption}</Label>}
      </Screen>
    </Modal>
  </Card>
}

export default function AlbumDetail() {
  const { albumId } = useLocalSearchParams<{ albumId: string }>()
  const { session } = useAuth()
  const cache = useQueryClient()
  const [file, setFile] = useState<(PickedMedia & { mediaId?: string }) | null>(null)
  const [pickError, setPickError] = useState<unknown>(null)
  const [picking, setPicking] = useState(false)
  const selectionBusy = useRef(false)
  const album = useQuery({ queryKey: ['albums', 'detail', session?.user.id, albumId], queryFn: () => albumsApi.get(albumId) })
  const photos = useInfiniteQuery({
    queryKey: ['albums', 'media', session?.user.id, albumId],
    initialPageParam: undefined as string | undefined, queryFn: ({ pageParam }) => albumsApi.getMedia(albumId, pageParam, 12),
    getNextPageParam: page => page.nextCursor ?? undefined, enabled: !!album.data,
  })
  const add = useMutation({
    mutationFn: async (selected: PickedMedia & { mediaId?: string }) => {
      const mediaId = selected.mediaId ?? await uploadMedia(selected)
      setFile({ ...selected, mediaId })
      await albumsApi.addMedia(albumId, mediaId)
    },
    onSuccess: () => {
      setFile(null)
      void cache.invalidateQueries({ queryKey: ['albums'] })
    },
    onSettled: () => { selectionBusy.current = false },
  })
  const choose = async () => {
    if (selectionBusy.current) return
    selectionBusy.current = true
    setPicking(true)
    setPickError(null)
    add.reset()
    try {
      const selected = await pickMedia(['images'])
      if (selected) setFile(selected)
    } catch (error) {
      setPickError(error)
    } finally {
      selectionBusy.current = false
      setPicking(false)
    }
  }

  if (!album.data || album.error) return <Screen>{album.error ? <ErrorNotice error={album.error} retry={() => void album.refetch()} /> : <Loading />}</Screen>
  const canManage = album.data.canManage
  const busy = add.isPending || picking
  return <Screen>
    <AppHeader title={album.data.name} subtitle={`${album.data.photoCount} ảnh`} />
    {!!album.data.description && <Label>{album.data.description}</Label>}
    {canManage && <Card>
      {file && <PickedMediaPreview key={file.uri} file={file} />}
      <Button title={file ? 'Chọn ảnh khác' : 'Chọn ảnh để thêm'} disabled={busy} secondary onPress={() => void choose()} />
      {file && <Button title={add.isPending ? 'Đang thêm ảnh…' : 'Thêm vào album'} disabled={busy} onPress={() => {
        if (selectionBusy.current) return
        selectionBusy.current = true
        add.mutate(file)
      }} />}
      {!!(pickError || add.error) && <ErrorNotice error={pickError || add.error} />}
    </Card>}
    {photos.isPending && <Loading />}
    {photos.error && <ErrorNotice error={photos.error} retry={() => void photos.refetch()} />}
    {photos.isSuccess && !photos.data.pages[0]?.items.length && <Label muted>Album chưa có ảnh.</Label>}
    {photos.data?.pages.flatMap(page => page.items).map(photo => <PhotoCard key={photo.mediaId} photo={photo} albumId={albumId} canManage={canManage} />)}
    {photos.hasNextPage && <Button title="Xem thêm ảnh" secondary disabled={photos.isFetchingNextPage} onPress={() => void photos.fetchNextPage()} />}
  </Screen>
}
