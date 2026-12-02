import { useState } from 'react'
import { useQuery } from '@tanstack/react-query'
import { usersApi, type UserProfile } from '../api/users'
import { useAuth } from '../auth/AuthProvider'
import { Button, ErrorNotice, Field, Label, Loading } from './ui'

export function UserPicker({ onSelect, disabled }: { onSelect: (user: UserProfile) => void; disabled?: boolean }) {
  const { session } = useAuth()
  const [input, setInput] = useState('')
  const [term, setTerm] = useState('')
  const users = useQuery({
    queryKey: ['user-picker', session?.user.id, term],
    queryFn: () => usersApi.search(term, 0, 10),
    enabled: term.length >= 2,
  })
  const items = users.data?.items.filter(user => user.userId !== session?.user.id) ?? []
  const search = () => setTerm(input.trim())

  return <>
    <Field label="Tìm người theo tên" value={input} onChangeText={setInput} onSubmitEditing={search} returnKeyType="search" editable={!disabled} />
    <Button title="Tìm người" compact secondary disabled={disabled || input.trim().length < 2} onPress={search} />
    {term.length >= 2 && users.isPending && <Loading />}
    {users.error && <ErrorNotice error={users.error} retry={() => void users.refetch()} />}
    {users.isSuccess && items.length === 0 && <Label muted>Không tìm thấy người phù hợp.</Label>}
    {items.map(user => <Button key={user.userId} title={user.displayName} compact secondary disabled={disabled}
      onPress={() => { setTerm(''); setInput(''); onSelect(user) }} />)}
  </>
}
