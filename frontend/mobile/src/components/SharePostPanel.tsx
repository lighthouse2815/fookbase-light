import { useState } from 'react'
import { View } from 'react-native'
import { useInfiniteQuery, useMutation, useQueryClient } from '@tanstack/react-query'
import { groupsApi } from '../api/groups'
import { pagesApi } from '../api/pages'
import { postsApi, type CreatePostShareDetails } from '../api/posts'
import { useAuth } from '../auth/AuthProvider'
import { Button, ErrorNotice, Field, Label, Loading, styles } from './ui'

const destinations = { profile: 'Trang cá nhân', group: 'Nhóm', page: 'Trang' }
type Destination = keyof typeof destinations

export function SharePostPanel({ postId, onClose }: { postId: string; onClose: () => void }) {
  const { session } = useAuth()
  const cache = useQueryClient()
  const [type, setType] = useState<Destination>('profile')
  const [destinationId, setDestinationId] = useState<string | null>(null)
  const [caption, setCaption] = useState('')
  const groups = useInfiniteQuery({
    queryKey: ['share-groups', session?.user.id], queryFn: ({ pageParam }) => groupsApi.getMine(pageParam),
    initialPageParam: undefined as string | undefined, getNextPageParam: page => page.nextCursor ?? undefined,
    enabled: type === 'group',
  })
  const pages = useInfiniteQuery({
    queryKey: ['share-pages', session?.user.id], queryFn: ({ pageParam }) => pagesApi.mine(pageParam),
    initialPageParam: undefined as string | undefined, getNextPageParam: page => page.nextCursor ?? undefined,
    enabled: type === 'page',
  })
  const share = useMutation({
    mutationFn: (details: CreatePostShareDetails) => postsApi.share(postId, details),
    onSuccess: () => {
      void cache.invalidateQueries()
      onClose()
    },
  })
  const query = type === 'group' ? groups : type === 'page' ? pages : null
  const items = type === 'group' ? groups.data?.pages.flatMap(page => page.items) ?? []
    : type === 'page' ? pages.data?.pages.flatMap(page => page.items).filter(page => page.viewerRole === 'owner' || page.viewerRole === 'admin' || page.viewerRole === 'editor') ?? [] : []
  const selected = type === 'profile' ? session?.user.id : destinationId

  return <>
    <View style={styles.row}>{(Object.keys(destinations) as Destination[]).map(value => <Button key={value}
      title={destinations[value]} compact secondary={value !== type} disabled={share.isPending} onPress={() => { setType(value); setDestinationId(null) }} />)}</View>
    {query?.isPending && <Loading />}
    {query?.error && <ErrorNotice error={query.error} retry={() => void query.refetch()} />}
    {type !== 'profile' && query?.isSuccess && !items.length && <Label muted>Chưa có nơi phù hợp để chia sẻ.</Label>}
    {items.map(item => <Button key={item.id} title={item.name} compact secondary={selected !== item.id} disabled={share.isPending} onPress={() => setDestinationId(item.id)} />)}
    {query?.hasNextPage && <Button title="Xem thêm" secondary disabled={query.isFetchingNextPage} onPress={() => void query.fetchNextPage()} />}
    <Field label="Lời nhắn (không bắt buộc)" value={caption} onChangeText={setCaption} multiline editable={!share.isPending} />
    <Button title={share.isPending ? 'Đang chia sẻ…' : 'Chia sẻ bài viết'} disabled={!selected || share.isPending}
      onPress={() => { if (selected) share.mutate({ destinationType: type, destinationId: selected, caption: caption.trim() || undefined }) }} />
    {share.error && <ErrorNotice error={share.error} />}
    <Button title="Đóng" secondary disabled={share.isPending} onPress={onClose} />
  </>
}
