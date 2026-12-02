import { router } from 'expo-router'
import { useInfiniteQuery } from '@tanstack/react-query'
import { storiesApi } from '../../api/stories'
import { useAuth } from '../../auth/AuthProvider'
import { AppHeader, Button, Card, ErrorNotice, Label, Loading, Screen } from '../../components/ui'

export default function StoryArchive() {
  const { session } = useAuth()
  const archive = useInfiniteQuery({
    queryKey: ['story-archive', session?.user.id],
    initialPageParam: undefined as string | undefined,
    queryFn: ({ pageParam }) => storiesApi.archive(pageParam),
    getNextPageParam: page => page.nextCursor ?? undefined,
  })
  const items = archive.data?.pages.flatMap(page => page.items) ?? []
  return <Screen>
    <AppHeader title="Kho lưu trữ tin" />
    {archive.isPending && <Loading />}
    {archive.error && <ErrorNotice error={archive.error} retry={() => void archive.refetch()} />}
    {archive.isSuccess && items.length === 0 && <Label muted>Chưa có tin đã lưu trữ.</Label>}
    {items.map(story => <Card key={story.id}>
      <Label>{story.caption || (story.media.mediaType === 'video' ? 'Tin video' : 'Tin ảnh')}</Label>
      <Label muted>{new Date(story.createdAtUtc).toLocaleString('vi-VN')} · {story.viewerCount ?? 0} lượt xem</Label>
      <Button title="Mở tin" compact secondary onPress={() => router.push(`/stories/${story.id}`)} />
    </Card>)}
    {archive.hasNextPage && <Button title="Xem thêm tin" secondary disabled={archive.isFetchingNextPage} onPress={() => void archive.fetchNextPage()} />}
  </Screen>
}
