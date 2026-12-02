import { useState } from 'react'
import { router } from 'expo-router'
import { useMutation, useQueryClient } from '@tanstack/react-query'
import { pagesApi, type CreatePageDetails } from '../../api/pages'
import { AppHeader, Button, Card, ErrorNotice, Screen } from '../../components/ui'
import { emptyPage, PageFields } from '../../features/pages/PageFields'

export default function CreatePage() {
  const [draft, setDraft] = useState<CreatePageDetails>(emptyPage)
  const cache = useQueryClient()
  const create = useMutation({
    mutationFn: () => pagesApi.create({ name: draft.name.trim(), username: draft.username.trim(), category: draft.category.trim(), bio: draft.bio?.trim() }),
    onSuccess: page => {
      void cache.invalidateQueries({ queryKey: ['pages'] })
      router.replace(`/pages/${page.id}`)
    },
  })

  return <Screen>
    <AppHeader title="Tạo Trang" />
    <Card>
      <PageFields draft={draft} onChange={setDraft} disabled={create.isPending} />
      <Button title={create.isPending ? 'Đang tạo…' : 'Tạo Trang'} disabled={create.isPending || !draft.name.trim() || !draft.username.trim() || !draft.category.trim()} onPress={() => create.mutate()} />
      {create.error && <ErrorNotice error={create.error} />}
    </Card>
  </Screen>
}
