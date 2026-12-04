import { useEffect, useState } from 'react';
import { Alert, Pressable, ScrollView, StyleSheet, Text, View } from 'react-native';
import { Stack, router, useLocalSearchParams } from 'expo-router';
import { useInfiniteQuery, useMutation, useQueryClient } from '@tanstack/react-query';
import { ApiError } from '../api/client';
import { friendsApi, type Friend, type PagedResponse } from '../api/friends';
import { usersApi } from '../api/users';
import { useAuth } from '../auth/AuthProvider';
import { UserCard } from '../components/UserCard';
import { Button, ErrorNotice, Field, Label, Loading, Screen, styles, useTheme } from '../components/ui';

const tabs = [
  { id: 'friends', label: 'Bạn bè' },
  { id: 'mutual', label: 'Bạn chung' },
  { id: 'followers', label: 'Người theo dõi' },
  { id: 'following', label: 'Đang theo dõi' },
] as const;

type DirectoryTab = (typeof tabs)[number]['id'];
type DirectoryPerson = { userId: string; displayName: string; avatarUrl: string | null };
type DirectoryPage = { people: DirectoryPerson[]; next: number | string | undefined };
const pageSize = 20;

function nextOffset(offset: number, length: number, total: number) {
  return length > 0 && offset + length < total ? offset + length : undefined;
}

async function loadPage(
  userId: string,
  tab: DirectoryTab,
  pageParam: DirectoryPage['next'],
  search: string,
  signal: AbortSignal,
): Promise<DirectoryPage> {
  const offset = typeof pageParam === 'number' ? pageParam : 0;
  const cursor = typeof pageParam === 'string' ? pageParam : undefined;
  if (tab === 'friends') {
    const page = await usersApi.getFriends(userId, offset, pageSize, { signal }, search);
    return {
      people: page.items.flatMap(item => item.profile ? [item.profile] : []),
      next: nextOffset(page.offset, page.items.length, page.total),
    };
  }
  if (tab === 'mutual') {
    const page = await friendsApi.getMutualFriends(userId, offset, pageSize, { signal }, search);
    return { people: page.profiles, next: nextOffset(page.offset, page.userIds.length, page.count) };
  }

  const getFollowPage = tab === 'followers' ? usersApi.getFollowers : usersApi.getFollowing;
  const page = await getFollowPage(userId, cursor, pageSize, { signal }, search);
  return { people: page.items, next: page.nextCursor ?? undefined };
}

export default function Friends() {
  const { userId, tab, view } = useLocalSearchParams<{ userId?: string; tab?: string; view?: string }>();
  const { session } = useAuth();
  if (!session) return null;
  const viewerUserId = session.user.id;
  const ownerUserId = userId || viewerUserId;

  if (view === 'requests' && ownerUserId === viewerUserId) {
    return <FriendRequestManagement viewerUserId={viewerUserId} />;
  }

  const activeTab = tabs.find(item => item.id === tab)?.id ?? 'friends';
  return <RelationshipDirectory key={ownerUserId} tab={activeTab} ownerUserId={ownerUserId} viewerUserId={viewerUserId} />;
}

function RelationshipDirectory({ tab, ownerUserId, viewerUserId }: { tab: DirectoryTab; ownerUserId: string; viewerUserId: string }) {
  const theme = useTheme();
  const cache = useQueryClient();
  const own = ownerUserId === viewerUserId;
  const ownMutualTab = own && tab === 'mutual';
  const [input, setInput] = useState('');
  const [search, setSearch] = useState('');
  const searchPending = input.trim() !== search;

  useEffect(() => {
    const timer = setTimeout(() => setSearch(input.trim()), 250);
    return () => clearTimeout(timer);
  }, [input]);

  const query = useInfiniteQuery({
    queryKey: ['relationship-directory', viewerUserId, ownerUserId, tab, search],
    initialPageParam: undefined as DirectoryPage['next'],
    queryFn: ({ pageParam, signal }) => loadPage(ownerUserId, tab, pageParam, search, signal),
    getNextPageParam: page => page.next,
    enabled: !ownMutualTab && !searchPending,
    retry: false,
  });

  const unfriend = useMutation({
    mutationFn: friendsApi.unfriend,
    onSuccess: () => cache.invalidateQueries(),
  });

  const people = new Map<string, DirectoryPerson>();
  for (const page of query.data?.pages ?? []) {
    for (const person of page.people) people.set(person.userId, person);
  }

  const loadMore = () => void (query.hasNextPage ? query.fetchNextPage() : query.refetch());

  return <Screen>
    <Stack.Screen options={{ title: 'Bạn bè' }} />
    <ScrollView horizontal showsHorizontalScrollIndicator={false} contentContainerStyle={directoryStyles.tabs}>
      {tabs.map(item => (
        <Pressable key={item.id} accessibilityRole="tab" accessibilityState={{ selected: tab === item.id }}
          onPress={() => router.setParams({ tab: item.id })}
          style={[directoryStyles.tab, { borderBottomColor: tab === item.id ? theme.primary : theme.border }]}>
          <Text style={{ color: tab === item.id ? theme.primary : theme.muted, fontWeight: '700' }}>{item.label}</Text>
        </Pressable>
      ))}
    </ScrollView>
    {!ownMutualTab && <Field label="Tìm theo tên" placeholder="Nhập tên hiển thị" maxLength={100} value={input} onChangeText={setInput} />}
    {own && <Button compact secondary title="Lời mời kết bạn và tài khoản đã chặn" onPress={() => router.push({ pathname: '/friends', params: { view: 'requests' } })} />}
    {ownMutualTab ? <Label muted>Mở hồ sơ của người khác để xem bạn chung với họ.</Label> : searchPending || query.isPending ? <Loading /> : <>
      {people.size === 0 && !query.error && <Label muted>{query.hasNextPage ? 'Trang này chưa có hồ sơ hiển thị.' : search ? 'Không tìm thấy tên phù hợp.' : 'Danh sách chưa có ai.'}</Label>}
      {[...people.values()].map(person => (
        <UserCard key={person.userId} userId={person.userId} profile={person}>
          {own && tab === 'friends' && <Button compact secondary disabled={unfriend.isPending} title="Hủy kết bạn" onPress={() =>
            Alert.alert('Hủy kết bạn?', person.displayName, [
              { text: 'Quay lại', style: 'cancel' },
              { text: 'Hủy kết bạn', style: 'destructive', onPress: () => unfriend.mutate(person.userId) },
            ])} />}
        </UserCard>
      ))}
      {query.error && <ErrorNotice error={query.error instanceof ApiError && query.error.status === 404 ? new Error('Danh sách này hiện không thể xem.') : query.error} retry={loadMore} />}
      {unfriend.error && <ErrorNotice error={unfriend.error} />}
      {query.hasNextPage && <Button secondary title={query.isFetchingNextPage ? 'Đang tải…' : 'Xem thêm'} disabled={query.isFetching} onPress={loadMore} />}
    </>}
  </Screen>;
}

const requestTabs = [
  { id: 'incoming', label: 'Lời mời đến' },
  { id: 'outgoing', label: 'Đã gửi' },
  { id: 'blocked', label: 'Đã chặn' },
] as const;
type RequestTab = (typeof requestTabs)[number]['id'];

interface FriendManagementItem {
  userId: string;
  requestId?: string;
  profile?: Friend['profile'];
}

function FriendRequestManagement({ viewerUserId }: { viewerUserId: string }) {
  const [mode, setMode] = useState<RequestTab>('incoming');
  const cache = useQueryClient();
  const query = useInfiniteQuery({
    queryKey: ['friends', viewerUserId, mode],
    initialPageParam: 0,
    queryFn: async ({ pageParam }): Promise<PagedResponse<FriendManagementItem>> => {
      if (mode === 'blocked') {
        return friendsApi.getBlockedUsers(pageParam, 30);
      }
      const getRequests = mode === 'incoming' ? friendsApi.getIncomingRequests : friendsApi.getOutgoingRequests;
      const page = await getRequests(pageParam, 30);
      return {
        ...page,
        items: page.items.map(request => ({
          userId: mode === 'incoming' ? request.senderUserId : request.receiverUserId,
          requestId: request.id,
          profile: (mode === 'incoming' ? request.senderProfile : request.receiverProfile) ?? null,
        })),
      };
    },
    getNextPageParam: page => nextOffset(page.offset, page.items.length, page.total),
  });

  const action = useMutation({
    mutationFn: (work: () => Promise<unknown>) => work(),
    onSuccess: () => cache.invalidateQueries(),
  });

  return <Screen>
    <Stack.Screen options={{ title: 'Lời mời kết bạn' }} />
    <View style={styles.row}>
      {requestTabs.map(item => <Button key={item.id} compact title={item.label} secondary={mode !== item.id} onPress={() => setMode(item.id)} />)}
    </View>
    {query.isPending && <Loading />}
    {query.data?.pages.flatMap(page => page.items).map(({ userId, requestId, profile }) => (
      <UserCard key={userId} userId={userId} profile={profile}>
        {mode === 'incoming' && requestId && <Button compact title="Chấp nhận" disabled={action.isPending} onPress={() => action.mutate(() => friendsApi.acceptRequest(requestId))} />}
        {mode === 'blocked'
          ? <Button compact secondary title="Bỏ chặn" disabled={action.isPending} onPress={() => action.mutate(() => friendsApi.unblock(userId))} />
          : requestId && <Button compact secondary title={mode === 'incoming' ? 'Từ chối' : 'Hủy lời mời'} disabled={action.isPending}
            onPress={() => action.mutate(() => mode === 'incoming' ? friendsApi.declineRequest(requestId) : friendsApi.cancelRequest(requestId))} />}
      </UserCard>
    ))}
    {query.error && <ErrorNotice error={query.error} retry={() => void query.refetch()} />}
    {action.error && <ErrorNotice error={action.error} />}
    {query.data?.pages[0].total === 0 && <Label muted>Danh sách đang trống.</Label>}
    {query.hasNextPage && <Button secondary title="Xem thêm" disabled={query.isFetching} onPress={() => void query.fetchNextPage()} />}
  </Screen>;
}

const directoryStyles = StyleSheet.create({
  tabs: { flexGrow: 1, gap: 4 },
  tab: { flexGrow: 1, minHeight: 44, paddingHorizontal: 10, justifyContent: 'center', alignItems: 'center', borderBottomWidth: 2 },
});
