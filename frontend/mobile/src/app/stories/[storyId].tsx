import { useEffect, useState } from 'react';
import { Alert, View } from 'react-native';
import { useLocalSearchParams, router } from 'expo-router';
import { useInfiniteQuery, useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { storiesApi } from '../../api/stories';
import { resolveProfileImageUrl } from '../../api/users';
import { ReactionButtons, reactionLabels } from '../../components/ReactionButtons';
import { useAuth } from '../../auth/AuthProvider';
import { MediaView } from '../../components/MediaView';
import { Avatar, Button, Card, ErrorNotice, Field, Label, Loading, Screen, styles } from '../../components/ui';
export default function Story() {
  const { storyId } = useLocalSearchParams<{ storyId: string }>(); const { session } = useAuth(); const [reply, setReply] = useState(''); const cache = useQueryClient();
  const query = useQuery({ queryKey: ['story', session?.user.id, storyId], queryFn: () => storiesApi.get(storyId) });
  const [showViewers, setShowViewers] = useState(false);
  const viewers = useInfiniteQuery({
    queryKey: ['story-viewers', session?.user.id, storyId],
    queryFn: ({ pageParam }) => storiesApi.viewers(storyId, pageParam),
    initialPageParam: undefined as string | undefined, getNextPageParam: page => page.nextCursor ?? undefined,
    enabled: showViewers && !!query.data?.canManage,
  });
  const action = useMutation({ mutationFn: (fn: () => Promise<unknown>) => fn(), onSuccess: () => cache.invalidateQueries() });
  useEffect(() => { if (query.data && !query.data.isViewed && !query.data.canManage) void storiesApi.markViewed(storyId).catch(() => {}); }, [storyId, query.data?.isViewed, query.data?.canManage]);
  if (query.error || !query.data) return <Screen>{query.error ? <ErrorNotice error={query.error} retry={() => void query.refetch()} /> : <Loading />}</Screen>;
  const s = query.data;
  return <Screen><Label title>{s.author.displayName}</Label><MediaView path={s.media.accessPath} /><Label>{s.caption}</Label><Label muted>Hết hạn: {new Date(s.expiresAtUtc).toLocaleString('vi-VN')}</Label>
    {!s.canManage && <ReactionButtons value={s.viewerReaction} disabled={action.isPending} onSelect={reaction => action.mutate(() =>
      s.viewerReaction === reaction ? storiesApi.removeReaction(storyId) : storiesApi.setReaction(storyId, reaction))} />}
    {!s.canManage && <Card><Field label="Trả lời tin" value={reply} onChangeText={setReply} /><Button title="Gửi trả lời" disabled={!reply.trim() || action.isPending} onPress={() => action.mutate(async () => { const c = await storiesApi.reply(storyId, reply); router.push(`/conversations/${c.conversationId}`); })} /></Card>}
    {s.canManage && <><Button title={showViewers ? 'Ẩn danh sách người xem' : `Xem người đã xem (${s.viewerCount ?? 0})`} secondary onPress={() => setShowViewers(!showViewers)} />
      {showViewers && <Card>
        {viewers.isPending && <Loading />}
        {viewers.error && <ErrorNotice error={viewers.error} retry={() => void viewers.refetch()} />}
        {viewers.data?.pages.flatMap(page => page.items).map(viewer => <View key={viewer.userId} style={styles.row}>
          <Avatar label={viewer.displayName} uri={viewer.avatarUrl ? resolveProfileImageUrl(viewer.avatarUrl) : null} size={34} />
          <View style={{ flex: 1 }}><Label>{viewer.displayName}</Label><Label muted>{new Date(viewer.viewedAtUtc).toLocaleString('vi-VN')}{viewer.reactionType ? ` · ${reactionLabels[viewer.reactionType]}` : ''}</Label></View>
        </View>)}
        {viewers.isSuccess && !viewers.data.pages[0]?.items.length && <Label muted>Chưa có ai xem tin này.</Label>}
        {viewers.hasNextPage && <Button title="Xem thêm" secondary disabled={viewers.isFetchingNextPage} onPress={() => void viewers.fetchNextPage()} />}
      </Card>}<Button secondary title="Xóa tin" onPress={() => Alert.alert('Xóa tin?', 'Tin sẽ không còn hiển thị.', [{ text:'Hủy', style:'cancel' }, { text:'Xóa', style:'destructive', onPress: () => action.mutate(async () => { await storiesApi.remove(storyId); router.replace('/stories'); }) }])} /></>}{action.error && <ErrorNotice error={action.error} />}
  </Screen>;
}
