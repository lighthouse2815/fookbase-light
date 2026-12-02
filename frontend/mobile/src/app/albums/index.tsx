import { useState } from 'react'
import { View } from 'react-native'
import { router, useLocalSearchParams } from 'expo-router'
import { useInfiniteQuery, useMutation, useQueryClient } from '@tanstack/react-query'
import { albumsApi, type AlbumPrivacy } from '../../api/albums'
import { useAuth } from '../../auth/AuthProvider'
import { AppHeader, Button, Card, ErrorNotice, Field, Label, Loading, Screen, styles } from '../../components/ui'

const privacyLabels = { public: 'Công khai', friends: 'Bạn bè', onlyMe: 'Chỉ mình tôi' }

export default function Albums() {
  const { userId } = useLocalSearchParams<{ userId?: string }>()
  const { session } = useAuth()
  const ownerId = userId ?? session?.user.id
  const cache = useQueryClient()
  const [creating, setCreating] = useState(false)
  const [name, setName] = useState('')
  const [description, setDescription] = useState('')
  const [privacy, setPrivacy] = useState<AlbumPrivacy>('friends')
  const albums = useInfiniteQuery({
    queryKey: ['albums', session?.user.id, ownerId],
    initialPageParam: undefined as string | undefined, queryFn: ({ pageParam }) => albumsApi.getUserAlbums(ownerId!, pageParam),
    getNextPageParam: page => page.nextCursor ?? undefined, enabled: !!ownerId,
  })
  const create = useMutation({
    mutationFn: () => albumsApi.create({ name: name.trim(), description: description.trim(), privacy }),
    onSuccess: album => {
      setName('')
      setDescription('')
      setCreating(false)
      void cache.invalidateQueries({ queryKey: ['albums'] })
      router.push(`/albums/${album.id}`)
    },
  })

  return <Screen>
    <AppHeader title="Album ảnh" />
    {ownerId === session?.user.id && <Button title={creating ? 'Đóng form tạo album' : 'Tạo album'} secondary disabled={create.isPending} onPress={() => setCreating(!creating)} />}
    {creating && <Card>
      <Field label="Tên album" value={name} onChangeText={setName} editable={!create.isPending} />
      <Field label="Mô tả" value={description} onChangeText={setDescription} multiline editable={!create.isPending} />
      <Label muted>Quyền riêng tư</Label>
      <View style={styles.row}>{(Object.keys(privacyLabels) as AlbumPrivacy[]).map(value =>
        <Button key={value} title={privacyLabels[value]} secondary={privacy !== value} compact disabled={create.isPending} onPress={() => setPrivacy(value)} />
      )}</View>
      <Button title="Tạo album" disabled={!name.trim() || create.isPending} onPress={() => create.mutate()} />
      {create.error && <ErrorNotice error={create.error} />}
    </Card>}
    {albums.isPending && <Loading />}
    {albums.error && <ErrorNotice error={albums.error} retry={() => void albums.refetch()} />}
    {albums.isSuccess && !albums.data.pages[0]?.items.length && <Label muted>Chưa có album ảnh hiển thị.</Label>}
    {albums.data?.pages.flatMap(page => page.items).map(album => <Card key={album.id}>
      <Label title>{album.name}</Label>
      <Label muted>{album.photoCount} ảnh · {privacyLabels[album.privacy as AlbumPrivacy] ?? album.privacy}</Label>
      <Button title="Mở album" secondary compact onPress={() => router.push(`/albums/${album.id}`)} />
    </Card>)}
    {albums.hasNextPage && <Button title="Xem thêm album" secondary disabled={albums.isFetchingNextPage} onPress={() => void albums.fetchNextPage()} />}
  </Screen>
}
