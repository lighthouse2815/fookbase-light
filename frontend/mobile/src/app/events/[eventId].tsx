import { useState } from 'react'
import { Alert, Linking, View } from 'react-native'
import { router, useLocalSearchParams } from 'expo-router'
import { Image } from 'expo-image'
import { useInfiniteQuery, useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { eventsApi } from '../../api/events'
import { resolveProfileImageUrl } from '../../api/users'
import { useAuth } from '../../auth/AuthProvider'
import { PostCard } from '../../components/PostCard'
import { Avatar, Button, Card, ErrorNotice, Label, Loading, Screen, styles } from '../../components/ui'

export default function EventDetail() {
  const { eventId } = useLocalSearchParams<{ eventId: string }>()
  const { session } = useAuth()
  const cache = useQueryClient()
  const [showPeople, setShowPeople] = useState(false)
  const [linkError, setLinkError] = useState<unknown>(null)
  const event = useQuery({ queryKey: ['events', 'detail', session?.user.id, eventId], queryFn: () => eventsApi.get(eventId) })
  const detail = event.data
  const people = useInfiniteQuery({
    queryKey: ['events', 'participants', session?.user.id, eventId],
    queryFn: ({ pageParam }) => eventsApi.participants(eventId, pageParam),
    initialPageParam: 0, getNextPageParam: page => page.items.length && page.offset + page.items.length < page.total ? page.offset + page.items.length : undefined,
    enabled: !!detail && showPeople,
  })
  const posts = useInfiniteQuery({
    queryKey: ['events', 'posts', session?.user.id, eventId],
    queryFn: ({ pageParam }) => eventsApi.posts(eventId, pageParam),
    initialPageParam: 0, getNextPageParam: page => page.items.length && page.offset + page.items.length < page.total ? page.offset + page.items.length : undefined,
    enabled: !!detail,
  })
  const action = useMutation({
    mutationFn: (work: () => Promise<unknown>) => work(),
    onSuccess: () => cache.invalidateQueries({ queryKey: ['events'] }),
  })
  if (!detail || event.error) return <Screen>{event.error ? <ErrorNotice error={event.error} retry={() => void event.refetch()} /> : <Loading />}</Screen>
  const updateResponse = (status: 'going' | 'interested') => action.mutate(() =>
    detail.viewerRsvpStatus === status ? eventsApi.removeRsvp(eventId) : eventsApi.rsvp(eventId, status))
  const link = detail.onlineUrl

  return <Screen>
    <Card>
      {detail.coverUrl && <Image source={resolveProfileImageUrl(detail.coverUrl)} style={{ height: 160, borderRadius: 10 }} contentFit="cover" />}
      <Label title>{detail.name}</Label>
      <Label muted>{detail.displayHost.name} · {new Date(detail.startsAtUtc).toLocaleString('vi-VN')}</Label>
      {!!detail.endsAtUtc && <Label muted>Kết thúc · {new Date(detail.endsAtUtc).toLocaleString('vi-VN')}</Label>}
      {!!detail.description && <Label>{detail.description}</Label>}
      {!!detail.locationName && <Label>{detail.locationName}</Label>}
      {!!detail.address && <Label muted>{detail.address}</Label>}
      {link && /^https:\/\//i.test(link) && <Button title="Mở liên kết sự kiện" secondary onPress={() => { setLinkError(null); void Linking.openURL(link).catch(setLinkError) }} />}
      {!!linkError && <ErrorNotice error={linkError} />}
      {detail.status === 'draft' && <Label muted>Bản nháp</Label>}
      {detail.status === 'cancelled' && <Label muted>Đã hủy</Label>}
      {detail.status === 'published' && <View style={styles.row}>
        <Button title={detail.viewerRsvpStatus === 'going' ? 'Bỏ tham gia' : 'Tham gia'} secondary={detail.viewerRsvpStatus === 'going'} disabled={action.isPending} onPress={() => updateResponse('going')} />
        <Button title={detail.viewerRsvpStatus === 'interested' ? 'Bỏ quan tâm' : 'Quan tâm'} secondary={detail.viewerRsvpStatus === 'interested'} disabled={action.isPending} onPress={() => updateResponse('interested')} />
      </View>}
      {detail.canManage && detail.status === 'draft' && <Button title="Công bố sự kiện" disabled={action.isPending} onPress={() => action.mutate(() => eventsApi.publish(eventId))} />}
      {detail.canManage && detail.status === 'published' && <Button title="Hủy sự kiện" danger disabled={action.isPending} onPress={() => Alert.alert('Hủy sự kiện?', detail.name, [
        { text: 'Quay lại', style: 'cancel' }, { text: 'Hủy sự kiện', style: 'destructive', onPress: () => action.mutate(() => eventsApi.cancel(eventId)) },
      ])} />}
      {action.error && <ErrorNotice error={action.error} />}
    </Card>
    <Button title={showPeople ? 'Ẩn danh sách người tham gia' : `Xem người tham gia (${detail.goingCount})`} secondary onPress={() => setShowPeople(!showPeople)} />
    {showPeople && <Card>
      {people.isPending && <Loading />}
      {people.error && <ErrorNotice error={people.error} retry={() => void people.refetch()} />}
      {people.data?.pages.flatMap(page => page.items).map(person => <View key={person.userId} style={styles.row}>
        <Avatar label={person.displayName} uri={resolveProfileImageUrl(person.avatarUrl)} size={36} />
        <Label>{person.displayName} · {person.status === 'going' ? 'Tham gia' : 'Quan tâm'}</Label>
      </View>)}
      {people.isSuccess && !people.data.pages[0]?.items.length && <Label muted>Chưa có người phản hồi.</Label>}
      {people.hasNextPage && <Button title="Xem thêm người tham gia" secondary disabled={people.isFetchingNextPage} onPress={() => void people.fetchNextPage()} />}
    </Card>}
    <Label title>Thảo luận</Label>
    {detail.canPost && <Button title="Đăng bài thảo luận" onPress={() => router.push({ pathname: '/posts/create', params: { eventId } })} />}
    {posts.isPending && <Loading />}
    {posts.error && <ErrorNotice error={posts.error} retry={() => void posts.refetch()} />}
    {posts.data?.pages.flatMap(page => page.items).map(post => <PostCard key={post.id} post={post} />)}
    {posts.isSuccess && !posts.data.pages[0]?.items.length && <Label muted>Chưa có bài thảo luận.</Label>}
    {posts.hasNextPage && <Button title="Xem thêm bài thảo luận" secondary disabled={posts.isFetchingNextPage} onPress={() => void posts.fetchNextPage()} />}
  </Screen>
}
