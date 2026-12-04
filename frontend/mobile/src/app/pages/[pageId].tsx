import { useState } from 'react'
import { Alert, View } from 'react-native'
import { Image } from 'expo-image'
import { router, useLocalSearchParams } from 'expo-router'
import { useInfiniteQuery, useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { pickMedia, uploadMedia } from '../../api/media'
import { pagesApi, type CreatePageDetails, type PageInvitation } from '../../api/pages'
import type { UserProfileSummary } from '../../api/search'
import { useAuth } from '../../auth/AuthProvider'
import { PostCard } from '../../components/PostCard'
import { UserPicker } from '../../components/UserPicker'
import { Avatar, Button, Card, ErrorNotice, Label, Loading, Screen, styles } from '../../components/ui'
import { PageFields } from '../../features/pages/PageFields'
import { usePageImage } from '../../features/pages/usePageImage'

const roles = { owner: 'Chủ sở hữu', admin: 'Quản trị viên', editor: 'Biên tập viên', moderator: 'Kiểm duyệt viên' }
const managedRoles = ['admin', 'editor', 'moderator'] as const

export default function PageDetail() {
  const { pageId } = useLocalSearchParams<{ pageId: string }>()
  const { session } = useAuth()
  const cache = useQueryClient()
  const [draft, setDraft] = useState<CreatePageDetails | null>(null)
  const [invitee, setInvitee] = useState<UserProfileSummary | null>(null)
  const [inviteRole, setInviteRole] = useState<PageInvitation['role']>('editor')
  const [showMembers, setShowMembers] = useState(false)
  const detail = useQuery({ queryKey: ['pages', 'detail', session?.user.id, pageId], queryFn: () => pagesApi.get(pageId) })
  const page = detail.data
  const avatarUrl = usePageImage(page, 'avatar')
  const coverUrl = usePageImage(page, 'cover')
  const role = page?.viewerRole
  const canManage = role === 'owner' || role === 'admin'
  const canPost = canManage || role === 'editor'
  const memberRoles = role === 'owner' ? managedRoles : managedRoles.slice(1)
  const posts = useInfiniteQuery({
    queryKey: ['pages', 'posts', session?.user.id, page?.id],
    queryFn: ({ pageParam }) => pagesApi.posts(page!.id, pageParam),
    initialPageParam: undefined as string | undefined,
    getNextPageParam: result => result.nextCursor ?? undefined,
    enabled: !!page,
  })
  const members = useInfiniteQuery({
    queryKey: ['pages', 'members', session?.user.id, page?.id],
    queryFn: ({ pageParam }) => pagesApi.members(page!.id, pageParam),
    initialPageParam: undefined as string | undefined,
    getNextPageParam: result => result.nextCursor ?? undefined,
    enabled: !!page && canManage && showMembers,
  })
  const action = useMutation({
    mutationFn: (work: () => Promise<unknown>) => work(),
    onSuccess: () => cache.invalidateQueries({ queryKey: ['pages'] }),
  })
  const busy = action.isPending
  if (!page || detail.error) return <Screen>{detail.error ? <ErrorNotice error={detail.error} retry={() => void detail.refetch()} /> : <Loading />}</Screen>
  const changeImage = (slot: 'avatarMediaId' | 'coverMediaId') => action.mutate(async () => {
    const file = await pickMedia(['images'])
    if (file) await pagesApi.setMedia(page.id, { [slot]: await uploadMedia(file) })
  })

  return <Screen>
    <Card>
      {coverUrl && <Image source={coverUrl} style={{ height: 160, borderRadius: 10 }} contentFit="cover" />}
      <Avatar label={page.name} uri={avatarUrl} size={68} />
      <Label title>{page.name}</Label>
      <Label muted>@{page.username} · {page.category} · {page.followerCount} người theo dõi</Label>
      {!!page.bio && <Label>{page.bio}</Label>}
      <View style={styles.row}>
        {page.status === 'published' && <Button title={page.isFollowing ? 'Bỏ theo dõi' : 'Theo dõi'} secondary disabled={busy}
          onPress={() => action.mutate(() => page.isFollowing ? pagesApi.unfollow(page.id) : pagesApi.follow(page.id))} />}
        {canPost && <Button title="Đăng bài với tư cách Trang" onPress={() => router.push({ pathname: '/posts/create', params: { pageId: page.id } })} />}
      </View>
      {action.error && <ErrorNotice error={action.error} />}
    </Card>
    {canManage && <Card>
      <Label title>Cài đặt Trang</Label>
      <Label muted>{page.status === 'published' ? 'Đã công bố' : 'Chưa công bố'}</Label>
      {draft ? <>
        <PageFields draft={draft} onChange={setDraft} disabled={busy} />
        <Button title="Lưu thông tin" disabled={busy || !draft.name.trim() || !draft.username.trim() || !draft.category.trim()} onPress={() => action.mutate(async () => {
          await pagesApi.update(page.id, { name: draft.name.trim(), username: draft.username.trim(), category: draft.category.trim(), bio: draft.bio?.trim() })
          setDraft(null)
        })} />
        <Button title="Hủy chỉnh sửa" secondary disabled={busy} onPress={() => setDraft(null)} />
      </> : <Button title="Sửa thông tin" secondary disabled={busy} onPress={() => setDraft(page)} />}
      <View style={styles.row}>
        <Button title="Đổi ảnh đại diện" compact secondary disabled={busy} onPress={() => changeImage('avatarMediaId')} />
        <Button title="Đổi ảnh bìa" compact secondary disabled={busy} onPress={() => changeImage('coverMediaId')} />
        {!!page.avatarUrl && <Button title="Gỡ ảnh đại diện" compact secondary disabled={busy} onPress={() => action.mutate(() => pagesApi.setMedia(page.id, { removeAvatar: true }))} />}
        {!!page.coverUrl && <Button title="Gỡ ảnh bìa" compact secondary disabled={busy} onPress={() => action.mutate(() => pagesApi.setMedia(page.id, { removeCover: true }))} />}
      </View>
      <Button title={page.status === 'published' ? 'Ẩn Trang' : 'Công bố Trang'} disabled={busy}
        onPress={() => action.mutate(() => page.status === 'published' ? pagesApi.unpublish(page.id) : pagesApi.publish(page.id))} />
      {role === 'owner' && <Button title="Xóa Trang" danger disabled={busy} onPress={() => Alert.alert('Xóa Trang?', page.name, [
        { text: 'Hủy', style: 'cancel' }, { text: 'Xóa', style: 'destructive', onPress: () => action.mutate(async () => { await pagesApi.delete(page.id); router.replace('/pages') }) },
      ])} />}
      <Button title={showMembers ? 'Ẩn quản lý thành viên' : 'Quản lý thành viên'} secondary onPress={() => setShowMembers(!showMembers)} />
    </Card>}
    {canManage && showMembers && <Card>
      <Label title>Người quản lý Trang</Label>
      {members.isPending && <Loading />}
      {members.error && <ErrorNotice error={members.error} retry={() => void members.refetch()} />}
      {members.data?.pages.flatMap(result => result.items).map(member => <View key={member.userId} style={{ gap: 6 }}>
        <Label>{member.displayName} · {roles[member.role]}</Label>
        {member.userId !== session?.user.id && member.role !== 'owner' && (role === 'owner' || member.role !== 'admin') && <View style={styles.row}>
          {memberRoles.filter(nextRole => nextRole !== member.role).map(nextRole => <Button key={nextRole} title={roles[nextRole]} compact secondary disabled={busy}
            onPress={() => action.mutate(() => pagesApi.changeMemberRole(page.id, member.userId, nextRole))} />)}
          <Button title="Gỡ quyền" danger compact disabled={busy} onPress={() => Alert.alert('Gỡ quyền quản lý?', member.displayName, [
            { text: 'Hủy', style: 'cancel' }, { text: 'Gỡ quyền', style: 'destructive', onPress: () => action.mutate(() => pagesApi.removeMember(page.id, member.userId)) },
          ])} />
          {role === 'owner' && <Button title="Chuyển quyền sở hữu" secondary compact disabled={busy} onPress={() => Alert.alert('Chuyển quyền sở hữu?', member.displayName, [
            { text: 'Hủy', style: 'cancel' }, { text: 'Chuyển quyền', onPress: () => action.mutate(() => pagesApi.transferOwnership(page.id, member.userId)) },
          ])} />}
        </View>}
      </View>)}
      {members.hasNextPage && <Button title="Xem thêm thành viên" secondary disabled={members.isFetchingNextPage} onPress={() => void members.fetchNextPage()} />}
      <Label title>Mời người quản lý</Label>
      <UserPicker onSelect={setInvitee} disabled={busy} />
      {invitee && <>
        <Label>{invitee.displayName}</Label>
        <View style={styles.row}>{memberRoles.map(nextRole => <Button key={nextRole} title={roles[nextRole]} compact secondary={inviteRole !== nextRole} disabled={busy} onPress={() => setInviteRole(nextRole)} />)}</View>
        <Button title="Gửi lời mời" disabled={busy} onPress={() => action.mutate(async () => { await pagesApi.invite(page.id, invitee.userId, inviteRole); setInvitee(null) })} />
      </>}
    </Card>}
    <Label title>Bài viết trên Trang</Label>
    {posts.isPending && <Loading />}
    {posts.error && <ErrorNotice error={posts.error} retry={() => void posts.refetch()} />}
    {posts.data?.pages.flatMap(result => result.items).map(post => <PostCard key={post.id} post={post} managePagePost={canPost} />)}
    {posts.isSuccess && !posts.data.pages[0]?.items.length && <Label muted>Trang chưa có bài viết.</Label>}
    {posts.hasNextPage && <Button title="Xem thêm bài viết" secondary disabled={posts.isFetchingNextPage} onPress={() => void posts.fetchNextPage()} />}
  </Screen>
}
