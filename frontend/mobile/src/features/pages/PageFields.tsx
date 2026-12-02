import type { CreatePageDetails } from '../../api/pages'
import { Field } from '../../components/ui'

export const emptyPage = { name: '', username: '', category: '', bio: '' }

export function PageFields({ draft, onChange, disabled }: {
  draft: CreatePageDetails
  onChange: (draft: CreatePageDetails) => void
  disabled: boolean
}) {
  return <>
    <Field label="Tên Trang" value={draft.name} onChangeText={name => onChange({ ...draft, name })} editable={!disabled} />
    <Field label="Tên định danh" value={draft.username} onChangeText={username => onChange({ ...draft, username })} autoCapitalize="none" editable={!disabled} />
    <Field label="Danh mục" value={draft.category} onChangeText={category => onChange({ ...draft, category })} editable={!disabled} />
    <Field label="Giới thiệu" value={draft.bio ?? ''} onChangeText={bio => onChange({ ...draft, bio })} multiline editable={!disabled} />
  </>
}
