import { useState } from 'react'
import { View } from 'react-native'
import { router } from 'expo-router'
import { useInfiniteQuery, useMutation, useQueryClient } from '@tanstack/react-query'
import { groupsApi, type Group } from '../../api/groups'
import { useAuth } from '../../auth/AuthProvider'
import { Button, Card, ErrorNotice, Field, Label, Loading, Screen, styles } from '../../components/ui'

export default function Groups() {
  const { session } = useAuth()
  const cache = useQueryClient()
  const [name, setName] = useState('')
  const [privacy, setPrivacy] = useState<Group['privacy']>('private')
  const [search, setSearch] = useState('')
  const [term, setTerm] = useState('')
  const [mine, setMine] = useState(false)
  const groups = useInfiniteQuery({
    queryKey: ['groups', session?.user.id, mine, term], initialPageParam: undefined as string | undefined,
    queryFn: ({ pageParam }) => mine ? groupsApi.getMine(pageParam) : groupsApi.discover(term, pageParam),
    getNextPageParam: page => page.nextCursor ?? undefined,
  })
  const invites = useInfiniteQuery({
    queryKey: ['group-invites', session?.user.id], initialPageParam: undefined as string | undefined,
    queryFn: ({ pageParam }) => groupsApi.getMyInvites(pageParam),
    getNextPageParam: page => page.nextCursor ?? undefined,
  })
  const create = useMutation({
    mutationFn: () => groupsApi.create({ name: name.trim(), privacy }),
    onSuccess: group => {
      setName('')
      void cache.invalidateQueries({ queryKey: ['groups'] })
      router.push(`/groups/${group.id}`)
    },
  })
  const respond = useMutation({ mutationFn: (work: () => Promise<unknown>) => work(), onSuccess: () => cache.invalidateQueries() })
  return <Screen>
    <Label title>Nhóm cộng đồng</Label>
    <Card>
      <Field label="Tên nhóm mới" value={name} onChangeText={setName} editable={!create.isPending} />
      <View style={styles.row}>
        <Button title="Công khai" compact secondary={privacy !== 'public'} disabled={create.isPending} onPress={() => setPrivacy('public')} />
        <Button title="Riêng tư" compact secondary={privacy !== 'private'} disabled={create.isPending} onPress={() => setPrivacy('private')} />
      </View>
      <Button title="Tạo nhóm" disabled={create.isPending || !name.trim()} onPress={() => create.mutate()} />
      {create.error && <ErrorNotice error={create.error} />}
    </Card>
    {invites.data?.pages.flatMap(page => page.items).filter(invite => invite.status === 'pending').map(invite => <Card key={invite.id}>
      <Label>Lời mời vào {invite.group?.name ?? 'nhóm'}</Label>
      <View style={styles.row}>
        <Button title="Chấp nhận" compact disabled={respond.isPending} onPress={() => respond.mutate(() => groupsApi.acceptInvite(invite.groupId, invite.id))} />
        <Button title="Từ chối" compact secondary disabled={respond.isPending} onPress={() => respond.mutate(() => groupsApi.declineInvite(invite.groupId, invite.id))} />
      </View>
    </Card>)}
    {(invites.error || respond.error) && <ErrorNotice error={invites.error ?? respond.error} />}
    {invites.hasNextPage && <Button title="Xem thêm lời mời" secondary disabled={invites.isFetchingNextPage} onPress={() => void invites.fetchNextPage()} />}
    <View style={styles.row}>
      <Button title="Khám phá" compact secondary={mine} onPress={() => setMine(false)} />
      <Button title="Nhóm của bạn" compact secondary={!mine} onPress={() => setMine(true)} />
    </View>
    {!mine && <>
      <Field label="Tìm nhóm" value={search} onChangeText={setSearch} returnKeyType="search" onSubmitEditing={() => setTerm(search.trim())} />
      <Button title="Tìm kiếm" secondary onPress={() => setTerm(search.trim())} />
    </>}
    {groups.isPending && <Loading />}
    {groups.data?.pages.flatMap(page => page.items).map(group => <Card key={group.id}>
      <Label title>{group.name}</Label>
      <Label muted>{group.memberCount} thành viên · {group.privacy === 'public' ? 'Công khai' : 'Riêng tư'}</Label>
      {!!group.description && <Label>{group.description}</Label>}
      <Button secondary title="Xem nhóm" onPress={() => router.push(`/groups/${group.id}`)} />
    </Card>)}
    {groups.error && <ErrorNotice error={groups.error} retry={() => void groups.refetch()} />}
    {groups.hasNextPage && <Button secondary title="Xem thêm" disabled={groups.isFetchingNextPage} onPress={() => void groups.fetchNextPage()} />}
  </Screen>
}
