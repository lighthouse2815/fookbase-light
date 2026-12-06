import { useState, type FormEvent } from 'react'
import AppDialog from '../../shared/components/AppDialog'
import SavedIcon from './SavedIcon'
import type { SavedCollection } from './savedCollections'

interface SavedCollectionDialogProps {
  collections: SavedCollection[]
  postId?: string
  onClose: () => void
  onCreate: (name: string) => void
  onToggle: (collectionId: string, checked: boolean) => void
}

export default function SavedCollectionDialog({ collections, postId, onClose, onCreate, onToggle }: SavedCollectionDialogProps) {
  const [creating, setCreating] = useState(!postId || collections.length === 0)
  const [name, setName] = useState('')

  const submit = (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault()
    if (name.trim()) onCreate(name.trim())
  }

  return (
    <AppDialog title={creating ? 'Tạo bộ sưu tập' : 'Lưu vào bộ sưu tập'} closeLabel="Đóng" onClose={onClose}>
      <p className="mt-2 text-sm text-text-muted">Bộ sưu tập được lưu trên trình duyệt này.</p>
      {creating ? (
        <form className="mt-4 grid gap-4" onSubmit={submit}>
          <label className="grid gap-1.5 text-sm font-semibold text-text">
            Tên bộ sưu tập
            <input
              data-dialog-initial-focus
              required
              maxLength={60}
              value={name}
              onChange={(event) => setName(event.target.value)}
              className="rounded-lg border border-border bg-bg px-3 py-2.5 font-normal outline-none focus:border-primary"
            />
          </label>
          <button type="submit" disabled={!name.trim()} className="saved-dialog-primary">Tạo bộ sưu tập</button>
        </form>
      ) : (
        <div className="mt-4 grid gap-2">
          {collections.map((collection) => (
            <label key={collection.id} className="flex min-w-0 cursor-pointer items-center gap-3 rounded-lg bg-bg p-3 text-sm text-text hover:bg-surface-2">
              <SavedIcon name="folder" />
              <span className="min-w-0 flex-1 wrap-break-word">{collection.name}</span>
              <input
                type="checkbox"
                checked={Boolean(postId && collection.postIds.includes(postId))}
                onChange={(event) => onToggle(collection.id, event.target.checked)}
                className="size-4 shrink-0 accent-primary"
              />
            </label>
          ))}
          <button type="button" onClick={() => setCreating(true)} className="saved-dialog-primary mt-2">
            <SavedIcon name="plus" /> Tạo bộ sưu tập mới
          </button>
        </div>
      )}
    </AppDialog>
  )
}
