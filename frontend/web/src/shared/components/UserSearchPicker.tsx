import { useEffect, useState } from 'react'
import { searchApi, type UserProfileSummary } from '../../api/search'
import { resolveProfileImageUrl } from '../../api/users'

interface UserSearchPickerProps {
  excludedUserIds?: readonly string[]
  onSelect: (user: UserProfileSummary) => void
  label?: string
}

const noExcludedUsers: readonly string[] = []

export default function UserSearchPicker({ excludedUserIds = noExcludedUsers, onSelect, label = 'Tìm theo tên hiển thị' }: UserSearchPickerProps) {
  const [query, setQuery] = useState('')
  const [result, setResult] = useState<{ query: string; users: UserProfileSummary[]; error?: boolean } | null>(null)
  const search = query.trim()
  const currentResult = result?.query === search ? result : null

  useEffect(() => {
    if (!search) return
    let ignored = false
    const excluded = new Set(excludedUserIds)
    const timer = window.setTimeout(() => {
      void searchApi.profiles(search, 0, 10)
        .then((page) => { if (!ignored) setResult({ query: search, users: page.items.filter((user) => !excluded.has(user.userId)) }) })
        .catch(() => { if (!ignored) setResult({ query: search, users: [], error: true }) })
    }, 250)
    return () => { ignored = true; window.clearTimeout(timer) }
  }, [search, excludedUserIds])

  return <div className="relative">
    <input aria-label={label} value={query} onChange={(event) => setQuery(event.target.value)} placeholder="Tìm theo tên hiển thị" className="w-full rounded border border-border bg-surface-2 px-2 py-1.5 text-sm text-text" />
    {search && !currentResult?.users.length && <p role="status" className="mt-2 text-xs text-text-muted">{currentResult?.error ? 'Không thể tìm người dùng.' : currentResult ? 'Không tìm thấy người phù hợp.' : 'Đang tìm…'}</p>}
    {search && !!currentResult?.users.length && <div className="absolute z-20 mt-1 max-h-60 w-full overflow-auto rounded-lg border border-border bg-surface shadow-xl">
      {currentResult.users.map((user) => <button key={user.userId} type="button" onClick={() => { onSelect(user); setQuery(''); setResult(null) }} className="flex w-full items-center gap-2 px-2 py-2 text-left text-sm text-text hover:bg-surface-2">
        <span className="grid h-7 w-7 shrink-0 place-items-center overflow-hidden rounded-full bg-primary text-[10px] font-bold text-white">{user.avatarUrl ? <img src={resolveProfileImageUrl(user.avatarUrl)} alt="" loading="lazy" className="h-full w-full object-cover" /> : user.displayName.slice(0, 2).toUpperCase()}</span>
        <span className="min-w-0 truncate font-semibold">{user.displayName}</span>
      </button>)}
    </div>}
  </div>
}
