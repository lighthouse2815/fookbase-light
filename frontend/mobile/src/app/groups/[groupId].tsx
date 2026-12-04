import { useState } from 'react'
import { Alert, View } from 'react-native'
import { Image } from 'expo-image'
import { router, useLocalSearchParams } from 'expo-router'
import { useInfiniteQuery, useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { groupsApi, type CreateGroupDetails, type GroupMember, type GroupRule } from '../../api/groups'
import { pickMedia, uploadMedia } from '../../api/media'
import type { UserProfileSummary } from '../../api/search'
import { useAuth } from '../../auth/AuthProvider'
import { PostCard } from '../../components/PostCard'
import { UserCard } from '../../components/UserCard'
import { UserPicker } from '../../components/UserPicker'
import { Button, Card, ErrorNotice, Field, Label, Loading, Screen, styles } from '../../components/ui'

const roles = { owner: 'Chủ nhóm', admin: 'Quản trị viên', moderator: 'Kiểm duyệt viên', member: 'Thành viên' }
const changeableRoles = ['member', 'moderator', 'admin'] as const

export default function GroupDetail() {
  const { groupId } = useLocalSearchParams<{ groupId: string }>()
  const { session } = useAuth()
  const cache = useQueryClient()
  const [draft, setDraft] = useState<CreateGroupDetails | null>(null)
  const [ruleDraft, setRuleDraft] = useState<Pick<GroupRule, 'title' | 'description' | 'sortOrder'> & { id?: string } | null>(null)
  const [showMembers, setShowMembers] = useState(false)
  const [showInvite, setShowInvite] = useState(false)
  const [invitee, setInvitee] = useState<UserProfileSummary | null>(null)
  const group = useQuery({ queryKey: ['group', session?.user.id, groupId], queryFn: () => groupsApi.get(groupId) })
  const detail = group.error ? undefined : group.data
  const role = detail?.viewerRole
  const canRead = !!detail && (detail.privacy === 'public' || !!role)
  const canManage = role === 'owner' || role === 'admin'
  const canModerate = canManage || role === 'moderator'
  const cover = useQuery({
    queryKey: ['group-cover', session?.user.id, groupId, detail?.coverUrl],
    queryFn: () => groupsApi.getCoverAccess(groupId),
    enabled: !!detail?.coverUrl,
  })
  const requests = useInfiniteQuery({
    queryKey: ['group-requests', session?.user.id, groupId], enabled: canModerate,
    initialPageParam: undefined as string | undefined, queryFn: ({ pageParam }) => groupsApi.getJoinRequests(groupId, pageParam),
    getNextPageParam: page => page.nextCursor ?? undefined,
  })
  const posts = useInfiniteQuery({
    queryKey: ['group-posts', session?.user.id, groupId], enabled: canRead,
    initialPageParam: undefined as string | undefined, queryFn: ({ pageParam }) => groupsApi.getPosts(groupId, pageParam),
    getNextPageParam: page => page.nextCursor ?? undefined,
  })
  const members = useInfiniteQuery({
    queryKey: ['group-members', session?.user.id, groupId], enabled: canRead && showMembers,
    initialPageParam: undefined as string | undefined, queryFn: ({ pageParam }) => groupsApi.getMembers(groupId, pageParam),
    getNextPageParam: page => page.nextCursor ?? undefined,
  })
  const rules = useQuery({ queryKey: ['group-rules', session?.user.id, groupId], queryFn: () => groupsApi.getRules(groupId), enabled: !!detail })
  const action = useMutation({ mutationFn: (work: () => Promise<unknown>) => work(), onSuccess: () => cache.invalidateQueries() })
  const busy = action.isPending
  if (!detail) return <Screen>{group.error ? <ErrorNotice error={group.error} retry={() => void group.refetch()} /> : <Loading />}</Screen>

  const settings = { name: detail.name, description: detail.description ?? '', privacy: detail.privacy }
  const changeRole = (member: GroupMember, nextRole: GroupMember['role']) => action.mutate(() => groupsApi.changeMemberRole(groupId, member.userId, nextRole))
  const saveRule = () => {
    if (!ruleDraft?.title.trim()) return
    action.mutate(async () => {
      const { id, title, description, sortOrder } = ruleDraft
      if (id) await groupsApi.updateRule(groupId, id, title.trim(), description?.trim() ?? '', sortOrder)
      else await groupsApi.createRule(groupId, title.trim(), description?.trim() ?? '', sortOrder)
      setRuleDraft(null)
    })
  }

  return <Screen>
    <Card>
      {cover.data?.url && <Image source={cover.data.url} contentFit="cover" style={{ height: 160, borderRadius: 10 }} />}
      <Label title>{detail.name}</Label>
      {!!detail.description && <Label>{detail.description}</Label>}
      <Label muted>{detail.memberCount} thành viên · {detail.privacy === 'public' ? 'Công khai' : 'Riêng tư'}</Label>
      {role ? <View style={styles.row}>
        <Button title="Viết bài trong nhóm" onPress={() => router.push({ pathname: '/posts/create', params: { groupId } })} />
        <Button title="Mời thành viên" secondary onPress={() => setShowInvite(!showInvite)} />
        {role !== 'owner' && <Button secondary title="Rời nhóm" disabled={busy} onPress={() => action.mutate(async () => {
          await groupsApi.leave(groupId)
          cache.removeQueries({ queryKey: ['group-posts', session?.user.id, groupId] })
          cache.removeQueries({ queryKey: ['group-members', session?.user.id, groupId] })
        })} />}
      </View> : <Button title={detail.privacy === 'public' ? 'Tham gia nhóm' : 'Yêu cầu tham gia'} disabled={busy} onPress={() => action.mutate(() => groupsApi.join(groupId))} />}
      {action.isSuccess && <Label muted>Đã cập nhật.</Label>}
      {action.error && <ErrorNotice error={action.error} />}
    </Card>

    {role && showInvite && <Card>
      <Label title>Mời thành viên</Label>
      <UserPicker onSelect={setInvitee} disabled={busy} />
      {invitee && <>
        <Label>{invitee.displayName}</Label>
        <Button title="Gửi lời mời" disabled={busy} onPress={() => action.mutate(async () => {
          await groupsApi.invite(groupId, invitee.userId)
          setInvitee(null)
        })} />
      </>}
    </Card>}

    {canManage && <Card>
      <Label title>Cài đặt nhóm</Label>
      {draft ? <>
        <Field label="Tên nhóm" value={draft.name} onChangeText={name => setDraft({ ...draft, name })} editable={!busy} />
        <Field label="Mô tả" value={draft.description} onChangeText={description => setDraft({ ...draft, description })} multiline editable={!busy} />
        <View style={styles.row}>
          <Button title="Công khai" compact secondary={draft.privacy !== 'public'} disabled={busy} onPress={() => setDraft({ ...draft, privacy: 'public' })} />
          <Button title="Riêng tư" compact secondary={draft.privacy !== 'private'} disabled={busy} onPress={() => setDraft({ ...draft, privacy: 'private' })} />
        </View>
        <Button title="Lưu cài đặt" disabled={busy || !draft.name.trim()} onPress={() => action.mutate(async () => {
          await groupsApi.update(groupId, { ...draft, name: draft.name.trim() })
          setDraft(null)
        })} />
        <Button title="Hủy chỉnh sửa" secondary disabled={busy} onPress={() => setDraft(null)} />
      </> : <Button title="Sửa thông tin nhóm" secondary disabled={busy} onPress={() => setDraft(settings)} />}
      <View style={styles.row}>
        <Button title="Đổi ảnh bìa" secondary compact disabled={busy} onPress={() => action.mutate(async () => {
          const file = await pickMedia(['images'])
          if (file) await groupsApi.update(groupId, { ...settings, coverMediaId: await uploadMedia(file) })
        })} />
        {!!detail.coverUrl && <Button title="Gỡ ảnh bìa" secondary compact disabled={busy}
          onPress={() => action.mutate(() => groupsApi.update(groupId, { ...settings, removeCover: true }))} />}
      </View>
      {role === 'owner' && <Button title="Xóa nhóm" danger disabled={busy} onPress={() => Alert.alert('Xóa nhóm?', detail.name, [
        { text: 'Hủy', style: 'cancel' }, { text: 'Xóa', style: 'destructive', onPress: () => action.mutate(async () => { await groupsApi.delete(groupId); router.replace('/groups') }) },
      ])} />}
    </Card>}

    <Card>
      <Label title>Nội quy nhóm</Label>
      {rules.error && <ErrorNotice error={rules.error} retry={() => void rules.refetch()} />}
      {rules.isSuccess && rules.data.length === 0 && <Label muted>Nhóm chưa có nội quy.</Label>}
      {rules.data?.map(rule => <View key={rule.id} style={{ gap: 6 }}>
        <Label>{rule.title}</Label>
        {!!rule.description && <Label muted>{rule.description}</Label>}
        {canManage && <View style={styles.row}>
          <Button title="Sửa nội quy" compact secondary disabled={busy} onPress={() => setRuleDraft(rule)} />
          <Button title="Xóa nội quy" compact danger disabled={busy} onPress={() => Alert.alert('Xóa nội quy?', rule.title, [
            { text: 'Hủy', style: 'cancel' }, { text: 'Xóa', style: 'destructive', onPress: () => action.mutate(() => groupsApi.deleteRule(groupId, rule.id)) },
          ])} />
        </View>}
      </View>)}
      {canManage && (ruleDraft ? <>
        <Field label="Tên nội quy" value={ruleDraft.title} onChangeText={title => setRuleDraft({ ...ruleDraft, title })} editable={!busy} />
        <Field label="Mô tả nội quy" value={ruleDraft.description ?? ''} onChangeText={description => setRuleDraft({ ...ruleDraft, description })} editable={!busy} multiline />
        <Button title="Lưu nội quy" disabled={busy || !ruleDraft.title.trim()} onPress={saveRule} />
        <Button title="Hủy" secondary disabled={busy} onPress={() => setRuleDraft(null)} />
      </> : <Button title="Thêm nội quy" secondary disabled={busy || !rules.isSuccess} onPress={() => {
        setRuleDraft({ title: '', description: '', sortOrder: Math.max(-1, ...(rules.data ?? []).map(rule => rule.sortOrder)) + 1 })
      }} />)}
    </Card>

    {canRead && <Button title={showMembers ? 'Ẩn thành viên' : 'Xem thành viên'} secondary onPress={() => setShowMembers(!showMembers)} />}
    {canRead && showMembers && <Card>
      <Label title>Thành viên</Label>
      {members.isPending && <Loading />}
      {members.error && <ErrorNotice error={members.error} retry={() => void members.refetch()} />}
      {members.data?.pages.flatMap(page => page.items).map(member => <View key={member.userId} style={{ gap: 6 }}>
        <Label>{member.displayName ?? 'Thành viên'} · {roles[member.role]}</Label>
        {role === 'owner' && member.userId !== session?.user.id && <View style={styles.row}>
          {changeableRoles.filter(nextRole => nextRole !== member.role).map(nextRole => <Button key={nextRole} title={roles[nextRole]} compact secondary disabled={busy}
            onPress={() => changeRole(member, nextRole)} />)}
          <Button title="Chuyển quyền chủ nhóm" compact secondary disabled={busy} onPress={() => Alert.alert('Chuyển quyền chủ nhóm?', member.displayName ?? '', [
            { text: 'Hủy', style: 'cancel' }, { text: 'Chuyển quyền', onPress: () => changeRole(member, 'owner') },
          ])} />
        </View>}
        {member.userId !== session?.user.id && ((role === 'owner' && member.role !== 'owner') || (role === 'admin' && member.role === 'member')) &&
          <Button title="Gỡ khỏi nhóm" compact danger disabled={busy} onPress={() => Alert.alert('Gỡ thành viên?', member.displayName ?? '', [
            { text: 'Hủy', style: 'cancel' }, { text: 'Gỡ', style: 'destructive', onPress: () => action.mutate(() => groupsApi.removeMember(groupId, member.userId)) },
          ])} />}
      </View>)}
      {members.hasNextPage && <Button title="Xem thêm thành viên" secondary disabled={members.isFetchingNextPage} onPress={() => void members.fetchNextPage()} />}
    </Card>}

    {canModerate && <>
      <Label title>Yêu cầu tham gia</Label>
      {requests.error && <ErrorNotice error={requests.error} retry={() => void requests.refetch()} />}
      {requests.data?.pages.flatMap(page => page.items).map(request => <UserCard key={request.id} userId={request.requesterUserId}>
        <Button title="Duyệt" disabled={busy} onPress={() => action.mutate(() => groupsApi.approveJoinRequest(groupId, request.id))} />
        <Button secondary title="Từ chối" disabled={busy} onPress={() => action.mutate(() => groupsApi.declineJoinRequest(groupId, request.id))} />
      </UserCard>)}
      {requests.hasNextPage && <Button title="Xem thêm yêu cầu" disabled={requests.isFetchingNextPage} onPress={() => void requests.fetchNextPage()} />}
    </>}
    {canRead && <>
      <Label title>Bài viết trong nhóm</Label>
      {posts.error && <ErrorNotice error={posts.error} retry={() => void posts.refetch()} />}
      {!posts.error && posts.data?.pages.flatMap(page => page.items).map(post => <PostCard key={post.id} post={post}
        removeGroupPost={canModerate ? () => groupsApi.removePost(groupId, post.id) : undefined} />)}
      {!posts.error && posts.hasNextPage && <Button secondary title="Xem thêm bài viết" disabled={posts.isFetchingNextPage} onPress={() => void posts.fetchNextPage()} />}
    </>}
  </Screen>
}
