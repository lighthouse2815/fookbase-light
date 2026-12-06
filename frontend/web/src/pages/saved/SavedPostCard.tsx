import { useEffect, useRef, useState } from 'react'
import { useQuery } from '@tanstack/react-query'
import { Link } from 'react-router-dom'
import { postsApi, type Post } from '../../api/posts'
import { reelsApi } from '../../api/reels'
import { resolveProfileImageUrl, usersApi } from '../../api/users'
import { showToast } from '../../shared/toastState'
import PostActionsMenu from '../feed/components/PostActionsMenu'
import { getPostBackgroundClass } from '../feed/components/postBackgrounds'
import SavedIcon from './SavedIcon'

interface SavedPostCardProps {
  post: Post
  userId: string
  inCollection: boolean
  removing: boolean
  onOrganize: () => void
  onShare: () => void
  onRemove: () => void
}

export default function SavedPostCard({ post, userId, inCollection, removing, onOrganize, onShare, onRemove }: SavedPostCardProps) {
  const previewRef = useRef<HTMLAnchorElement>(null)
  const [isNear, setIsNear] = useState(() => !('IntersectionObserver' in window))
  const [failedUrl, setFailedUrl] = useState<string>()
  const reel = post.contentType === 'reel'
  const mediaId = post.mediaIds[0]
  const path = reel ? `/reels?reel=${post.id}` : `/posts/${post.id}`
  const hasMedia = reel || Boolean(mediaId)

  useEffect(() => {
    if (!hasMedia || isNear || !previewRef.current) return
    const observer = new IntersectionObserver(([entry]) => {
      if (!entry.isIntersecting) return
      setIsNear(true)
      observer.disconnect()
    }, { rootMargin: '240px 0px' })
    observer.observe(previewRef.current)
    return () => observer.disconnect()
  }, [hasMedia, isNear])

  const { data: author } = useQuery({
    queryKey: ['profile', userId, post.authorUserId],
    queryFn: ({ signal }) => usersApi.getById(post.authorUserId!, { signal }),
    enabled: !post.displayAuthor && Boolean(post.authorUserId),
  })
  const { data: media } = useQuery({
    queryKey: ['saved-post-preview', userId, post.id, reel ? 'reel-poster' : mediaId],
    queryFn: () => reel ? reelsApi.getPosterAccess(post.id) : postsApi.getMediaAccess(post.id, mediaId),
    enabled: hasMedia && isNear,
  })

  const authorName = post.displayAuthor?.name ?? author?.displayName
  const avatarUrl = post.displayAuthor?.avatarUrl ?? author?.avatarUrl
  const video = reel || media?.mediaType === 'video'
  const kind = reel ? 'Thước phim' : video ? 'Video' : 'Bài viết'
  const title = post.content.trim() || (video ? 'Xem video' : hasMedia ? 'Xem ảnh trong bài viết' : 'Mở bài viết')
  const previewUrl = media?.url
  const showPreview = previewUrl && previewUrl !== failedUrl
  const backgroundClass = !hasMedia ? getPostBackgroundClass(post.textBackground) : undefined

  const copyLink = async () => {
    try {
      await navigator.clipboard.writeText(new URL(path, window.location.origin).href)
      showToast('Đã sao chép liên kết.', 'success')
    } catch {
      showToast('Không thể sao chép liên kết.')
    }
  }

  return (
    <article className="saved-card">
      <Link ref={previewRef} to={path} className={`saved-preview ${backgroundClass ?? ''}`} aria-label={`Mở ${kind.toLowerCase()}`}>
        {showPreview ? (
          video && !reel
            ? <video src={`${previewUrl}#t=0.1`} preload="metadata" muted playsInline aria-hidden="true" onError={() => setFailedUrl(previewUrl)} />
            : <img src={previewUrl} loading="lazy" decoding="async" alt="" onError={() => setFailedUrl(previewUrl)} />
        ) : !video && <SavedIcon name={hasMedia ? 'image' : 'note'} />}
        {video && <span className="saved-play"><SavedIcon name="play" /></span>}
        {post.mediaIds.length > 1 && <span className="saved-media-count">+{post.mediaIds.length - 1}</span>}
      </Link>

      <div className="saved-card-body">
        <p className="saved-kind">{kind}</p>
        <h3><Link to={path}>{title}</Link></h3>
        {authorName && <p className="saved-author">
          <span className="saved-avatar">
            {avatarUrl ? <img src={resolveProfileImageUrl(avatarUrl)} loading="lazy" decoding="async" alt="" /> : authorName.slice(0, 1).toUpperCase()}
          </span>
          <span title={authorName}>{authorName}</span>
        </p>}
      </div>

      <div className="saved-actions">
        <button type="button" className="saved-organize" onClick={onOrganize}>
          <SavedIcon name={inCollection ? 'check' : 'folder'} />
          <span>{inCollection ? 'Trong bộ sưu tập' : 'Thêm vào bộ sưu tập'}</span>
        </button>
        <button type="button" onClick={onShare} aria-label="Chia sẻ" title="Chia sẻ"><SavedIcon name="share" /></button>
        <PostActionsMenu label="Tùy chọn bài đã lưu" icon={<SavedIcon name="more" />}>
          <button role="menuitem" type="button" className="saved-menu-item" onClick={() => void copyLink()}><SavedIcon name="link" /> Sao chép liên kết</button>
          <button role="menuitem" type="button" className="saved-menu-item" disabled={removing} onClick={onRemove}><SavedIcon name="bookmark" /> Bỏ lưu</button>
        </PostActionsMenu>
      </div>
    </article>
  )
}
