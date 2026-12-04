import { router } from 'expo-router';
import { View } from 'react-native';
import { useInfiniteQuery, useMutation, useQueryClient } from '@tanstack/react-query';
import { notificationsApi, type AppNotification } from '../../api/notifications';
import { useAuth } from '../../auth/AuthProvider';
import { AppHeader, Avatar, Button, Card, ErrorNotice, Label, Loading, Screen } from '../../components/ui';
const labels: Record<string, string> = { FriendRequestReceived: 'đã gửi lời mời kết bạn', FriendRequestAccepted: 'đã chấp nhận kết bạn', UserFollowed: 'đã theo dõi bạn', PostReaction: 'đã bày tỏ cảm xúc với bài viết', PostComment: 'đã bình luận', CommentReaction: 'đã bày tỏ cảm xúc với bình luận', PostShared: 'đã chia sẻ bài viết', PostMention: 'đã nhắc đến bạn', CommentMention: 'đã nhắc đến bạn trong bình luận', GroupInvite: 'đã mời bạn vào nhóm', GroupJoinApproved: 'đã duyệt yêu cầu vào nhóm', StoryReaction: 'đã phản hồi tin của bạn', PageRoleInvite: 'đã mời bạn quản lý Trang', EventInvite: 'đã mời bạn tham gia sự kiện', EventUpdated: 'đã cập nhật sự kiện', EventCancelled: 'đã hủy sự kiện' };
export function notificationPath(n: AppNotification): string | null {
  if (!n.entityId) return null;
  switch (n.entityType) {
    case 'Post': return `/posts/${n.entityId}`;
    case 'Comment': return n.parentEntityId ? `/posts/${n.parentEntityId}` : null;
    case 'Group': return `/groups/${n.entityId}`;
    case 'GroupInvite': case 'GroupJoinRequest': return n.parentEntityId ? `/groups/${n.parentEntityId}` : '/groups';
    case 'FriendRequest': return '/friends?view=requests';
    case 'UserFollow': return n.actorUserId ? `/profile/${n.actorUserId}` : null;
    case 'Page': return `/pages/${n.entityId}`;
    case 'Event': return `/events/${n.entityId}`;
    case 'PageRoleInvitation': return '/pages';
    case 'Story': return `/stories/${n.entityId}`;
    default: return null;
  }
}
export default function Notifications() {
  const { session } = useAuth(); const cache = useQueryClient();
  const query = useInfiniteQuery({ queryKey: ['notifications', session?.user.id], initialPageParam: undefined as string | undefined, queryFn: ({ pageParam }) => notificationsApi.getPage(pageParam), getNextPageParam: p => p.nextCursor ?? undefined });
  const read = useMutation({ mutationFn: (id?: string) => id ? notificationsApi.markRead(id) : notificationsApi.markAllRead(), onSuccess: () => cache.invalidateQueries() });
  return <Screen><AppHeader title="Thông báo" /><Button secondary title="Đánh dấu tất cả đã đọc" disabled={read.isPending} onPress={() => read.mutate(undefined)} />{query.isPending && <Loading />}
    {query.data?.pages.flatMap(page => page.items).map(notification => {
      const path = notificationPath(notification);
      const { announcement } = notification;
      return <Card key={notification.id} style={notificationStyles.card}>
        <View style={notificationStyles.row}>
          <Avatar label={notification.actorDisplayName ?? 'Fookbase'} size={44} />
          <View style={{ flex: 1, gap: 3 }}>
            <Label numberOfLines={3} style={announcement ? { fontWeight: '600' } : undefined}>
              {!notification.isRead ? '● ' : ''}
              {announcement?.title ?? `${notification.actorDisplayName ?? 'Fookbase'} ${labels[notification.type] ?? 'có cập nhật mới cho bạn'}`}
            </Label>
            {announcement && <Label>{announcement.body}</Label>}
            <Label muted style={{ fontSize: 12 }}>{new Date(notification.createdAtUtc).toLocaleString('vi-VN')}</Label>
          </View>
        </View>
        {path && <Button compact secondary title="Xem nội dung" onPress={() => { read.mutate(notification.id); router.push(path); }} />}
        {!path && !announcement && <Label muted>Nội dung này hiện có trên website Fookbase Light.</Label>}
        {!notification.isRead && <Button compact secondary title="Đánh dấu đã đọc" onPress={() => read.mutate(notification.id)} disabled={read.isPending} />}
      </Card>;
    })}
    {query.error && <ErrorNotice error={query.error} retry={() => void query.refetch()} />}{read.error && <ErrorNotice error={read.error} />}{query.hasNextPage && <Button title="Xem thêm" onPress={() => void query.fetchNextPage()} disabled={query.isFetchingNextPage} />}
  </Screen>;
}

const notificationStyles = {
  card: { gap: 10 },
  row: { flexDirection: 'row' as const, alignItems: 'flex-start' as const, gap: 10 },
};
