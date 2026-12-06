export interface SavedCollection {
  id: string
  name: string
  postIds: string[]
}

export function readSavedCollections(key: string): SavedCollection[] {
  try {
    const stored: unknown = JSON.parse(localStorage.getItem(key) ?? '[]')
    if (!Array.isArray(stored)) return []
    return stored.filter((item): item is SavedCollection =>
      item && typeof item.id === 'string' && typeof item.name === 'string' &&
      Array.isArray(item.postIds) && item.postIds.every((id: unknown) => typeof id === 'string'))
  } catch {
    return []
  }
}
