import { useCallback, useEffect, useRef, useState } from 'react'
import { useQueryClient } from '@tanstack/react-query'
import { Link, Navigate, useParams } from 'react-router-dom'
import { ApiError } from '../../api/client'
import { friendsApi, type Friend, type PagedResponse } from '../../api/friends'
import { postsApi } from '../../api/posts'
import type { Post } from '../../api/posts'
import { resolveProfileImageUrl, usersApi } from '../../api/users'
import type { UserProfile } from '../../api/users'
import { useAuth } from '../../auth/useAuth'
import { formatNumber } from '../../shared/formatNumber'
import { usePreferences } from '../../preferences'
import ReportButton from '../../shared/components/ReportButton'
import PaginationControls from '../../shared/components/PaginationControls'
import LivePostCard from '../feed/components/LivePostCard'
import PostActionsMenu from '../feed/components/PostActionsMenu'

export default function UserProfilePage() {
  const { userId } = useParams()
  const { session } = useAuth()
  const queryClient = useQueryClient()
  const { t } = usePreferences()
  const [profile, setProfile] = useState<UserProfile | null>(null)
  const [mutualFriendCount, setMutualFriendCount] = useState(0)
  const [visibleFriends, setVisibleFriends] = useState<PagedResponse<Friend> | null>(null)
  const [posts, setPosts] = useState<Post[]>([])
  const [photoPreview, setPhotoPreview] = useState<{ userId: string; items: { mediaId: string; url: string }[] } | null>(null)
  const [postsTotal, setPostsTotal] = useState(0)
  const [postsOffset, setPostsOffset] = useState(0)
  const [isLoading, setIsLoading] = useState(true)
  const [isLoadingMorePosts, setIsLoadingMorePosts] = useState(false)
  const [isUpdating, setIsUpdating] = useState(false)
  const [error, setError] = useState<string | null>(null)
  const [postsPageError, setPostsPageError] = useState<string | null>(null)
  const profileRequestGenerationRef = useRef(0)
  const canShowAudienceDetails = profile?.userId === userId && !isLoading && !isUpdating
  const friendCount = canShowAudienceDetails ? visibleFriends?.total ?? null : null
  const dateOfBirth = canShowAudienceDetails ? profile?.dateOfBirth : null
  const photos = photoPreview && photoPreview.userId === userId ? photoPreview.items : null
  const birthday = dateOfBirth
    ? new Date(dateOfBirth).toLocaleDateString('vi-VN', { day: 'numeric', month: 'numeric', timeZone: 'UTC' })
    : null

  useEffect(() => {
    if (!userId || !canShowAudienceDetails) return

    let active = true
    const media = new Map(posts.flatMap((post) =>
      post.mediaIds.map((mediaId) => [mediaId, post.id] as const)))

    void (async () => {
      const items: { mediaId: string; url: string }[] = []
      const entries = [...media]
      for (let index = 0; active && items.length < 6 && index < entries.length; index += 6) {
        const results = await Promise.allSettled(entries.slice(index, index + 6).map(([mediaId, postId]) =>
          postsApi.getMediaAccess(postId, mediaId)))
        for (const result of results) {
          if (result.status === 'fulfilled' && result.value.mediaType === 'image') items.push(result.value)
        }
      }
      if (active) setPhotoPreview({ userId, items: items.slice(0, 6) })
    })()

    return () => { active = false }
  }, [canShowAudienceDetails, posts, userId])

  const loadProfile = useCallback(async () => {
    if (!userId) return
    const requestGeneration = ++profileRequestGenerationRef.current
    setPhotoPreview(null)
    setIsLoading(true)
    setError(null)

    const [profileResult, mutualFriendsResult, postsResult, visibleFriendsResult] = await Promise.allSettled([
      usersApi.getById(userId),
      friendsApi.getMutualFriends(userId, 0, 1),
      postsApi.getByUser(userId),
      friendsApi.getVisibleFriends(userId, 0, 6, { cache: 'no-store' }),
    ])
    if (requestGeneration !== profileRequestGenerationRef.current) return

    if (profileResult.status === 'rejected') {
      setProfile(null)
      setMutualFriendCount(0)
      setVisibleFriends(null)
      setPosts([])
      setPostsTotal(0)
      setPostsOffset(0)
      setPostsPageError(null)
      setError(profileResult.reason instanceof ApiError ? profileResult.reason.message : t('unableLoadProfile'))
      setIsLoading(false)
      return
    }

    setProfile(profileResult.value)
    setVisibleFriends(visibleFriendsResult.status === 'fulfilled' ? visibleFriendsResult.value : null)
    setMutualFriendCount(mutualFriendsResult.status === 'fulfilled' ? mutualFriendsResult.value.count : 0)
    if (postsResult.status === 'fulfilled') {
      setPosts(postsResult.value.items)
      setPostsTotal(postsResult.value.total)
      setPostsOffset(postsResult.value.offset + postsResult.value.items.length)
      setPostsPageError(null)
    }
    if (postsResult.status === 'rejected') {
      setError(postsResult.reason instanceof ApiError ? postsResult.reason.message : t('unableLoadProfile'))
    }
    setIsLoading(false)
  }, [t, userId])

  const refreshProfileRelationshipState = useCallback(async () => {
    if (!userId) return
    const requestGeneration = ++profileRequestGenerationRef.current
    setPhotoPreview(null)
    const [profileResult, mutualFriendsResult, visibleFriendsResult] = await Promise.allSettled([
      usersApi.getById(userId),
      friendsApi.getMutualFriends(userId, 0, 1),
      friendsApi.getVisibleFriends(userId, 0, 6, { cache: 'no-store' }),
    ])
    if (requestGeneration !== profileRequestGenerationRef.current) return

    setVisibleFriends(visibleFriendsResult.status === 'fulfilled' ? visibleFriendsResult.value : null)
    if (profileResult.status === 'fulfilled') {
      setProfile(profileResult.value)
    } else if (profileResult.reason instanceof ApiError && [403, 404].includes(profileResult.reason.status)) {
      setProfile(null)
      setError(profileResult.reason.message)
      setPosts([])
      setPostsTotal(0)
      setPostsOffset(0)
      setPostsPageError(null)
    }
    setMutualFriendCount(mutualFriendsResult.status === 'fulfilled' ? mutualFriendsResult.value.count : 0)
  }, [userId])

  useEffect(() => {
    const timeoutId = window.setTimeout(() => {
      void loadProfile()
    }, 0)

    return () => window.clearTimeout(timeoutId)
  }, [loadProfile])

  if (!userId || userId === session!.user.id) return <Navigate to="/profile" replace />

  const updateRelationship = async (action: () => Promise<unknown>, reloadPosts = false) => {
    setIsUpdating(true)
    setError(null)

    try {
      await action()
      void queryClient.invalidateQueries({ queryKey: ['relationship-directory'] })
      if (reloadPosts) {
        await loadProfile()
      } else {
        await refreshProfileRelationshipState()
      }
    } catch (requestError) {
      setError(requestError instanceof ApiError ? requestError.message : t('unableUpdateRelationship'))
    } finally {
      setIsUpdating(false)
    }
  }

  const updateFollow = async () => {
    if (!profile) return

    setIsUpdating(true)
    setError(null)

    try {
      if (profile.isFollowing) {
        await usersApi.unfollow(profile.userId)
      } else {
        await usersApi.follow(profile.userId)
      }
      void queryClient.invalidateQueries({ queryKey: ['relationship-directory'] })
      setProfile((currentProfile) => currentProfile && currentProfile.userId === profile.userId
        ? {
            ...currentProfile,
            isFollowing: !profile.isFollowing,
            followerCount: currentProfile.followerCount + (profile.isFollowing ? -1 : 1),
          }
        : currentProfile)
      await refreshProfileRelationshipState()
    } catch (requestError) {
      setError(requestError instanceof ApiError ? requestError.message : t('unableUpdateRelationship'))
    } finally {
      setIsUpdating(false)
    }
  }

  const blockProfile = async () => {
    setIsUpdating(true)
    setError(null)

    try {
      await friendsApi.block(userId)
      queryClient.removeQueries({ queryKey: ['relationship-directory'] })
      ++profileRequestGenerationRef.current
      setProfile(null)
      setError(t('relationshipUnavailable'))
      setMutualFriendCount(0)
      setVisibleFriends(null)
      setPosts([])
      setPostsTotal(0)
      setPostsOffset(0)
      setPostsPageError(null)
      setIsLoading(false)
    } catch (requestError) {
      setError(requestError instanceof ApiError ? requestError.message : t('unableUpdateRelationship'))
    } finally {
      setIsUpdating(false)
    }
  }

  const loadMorePosts = async () => {
    if (!userId) return
    setIsLoadingMorePosts(true)
    setPostsPageError(null)
    try {
      const page = await postsApi.getByUser(userId, postsOffset)
      setPosts((current) => [...current, ...page.items.filter((post) => !current.some((item) => item.id === post.id))])
      setPostsTotal(page.total)
      setPostsOffset(page.offset + page.items.length)
    } catch (requestError) {
      setPostsPageError(requestError instanceof ApiError ? requestError.message : t('unableLoadPosts'))
    } finally {
      setIsLoadingMorePosts(false)
    }
  }

  const renderRelationshipAction = () => {
    if (!profile || profile.userId !== userId || !profile.friendshipState) return null

    const { friendshipState, requestId } = profile
    const actionClass = 'px-4 py-2 rounded-lg font-semibold text-sm border-none cursor-pointer disabled:opacity-60'
    switch (friendshipState) {
      case 'none':
        return <button type="button" onClick={() => void updateRelationship(() => friendsApi.sendRequest(userId))} disabled={isUpdating} className={`${actionClass} bg-primary hover:bg-primary-dark text-white`}>{t('addFriend')}</button>
      case 'request_sent':
        if (!requestId) return null
        return <button type="button" onClick={() => void updateRelationship(() => friendsApi.cancelRequest(requestId))} disabled={isUpdating} className={`${actionClass} bg-surface-2 hover:bg-surface-hover text-text border border-border`}>{t('cancelRequest')}</button>
      case 'request_received':
        if (!requestId) return null
        return (
          <div className="flex gap-2">
            <button type="button" onClick={() => void updateRelationship(() => friendsApi.acceptRequest(requestId), true)} disabled={isUpdating} className={`${actionClass} bg-primary hover:bg-primary-dark text-white`}>{t('accept')}</button>
            <button type="button" onClick={() => void updateRelationship(() => friendsApi.declineRequest(requestId))} disabled={isUpdating} className={`${actionClass} bg-surface-2 hover:bg-surface-hover text-text border border-border`}>{t('decline')}</button>
          </div>
        )
      case 'friends':
        return <button type="button" onClick={() => void updateRelationship(() => friendsApi.unfriend(userId), true)} disabled={isUpdating} className={`${actionClass} bg-surface-2 hover:bg-surface-hover text-text border border-border`}>{t('unfriend')}</button>
      default:
        return <span className="text-sm text-text-muted">{t('relationshipUnavailable')}</span>
    }
  }

  return (
    <div className="min-h-screen bg-bg" style={{ animation: 'fade-in 0.25s ease both' }}>
      {isLoading && <p className="mx-auto max-w-[1120px] px-4 py-6 text-sm text-text-muted sm:px-8">{t('loadingProfile')}</p>}
      {error && <p className="mx-auto mt-4 max-w-[1120px] rounded-lg border border-[#e41e3f]/40 bg-[#e41e3f]/10 px-3 py-2 text-sm text-[#ff8a9b] sm:px-8">{error}</p>}
      {profile && (
        <>
          <section className="border-b border-border bg-surface shadow-sm">
            <div className="relative mx-auto h-[280px] w-full max-w-[1120px] sm:h-[320px] md:h-[380px]">
              <div className="absolute inset-0 overflow-hidden rounded-b-2xl bg-gradient-to-b from-surface-3 via-surface-2 to-surface-3">
                {profile.coverUrl && <img src={resolveProfileImageUrl(profile.coverUrl)} alt="" className="absolute inset-0 h-full w-full object-cover" />}
                <div className="absolute inset-0 bg-gradient-to-t from-surface/50 via-transparent to-transparent" />
              </div>
            </div>

            <div className="mx-auto max-w-[1120px] px-4 sm:px-8">
              <div className="flex flex-col items-center gap-4 py-4 md:flex-row md:items-center">
                <div className="flex h-[168px] w-[168px] shrink-0 items-center justify-center overflow-hidden rounded-full border-4 border-surface bg-primary text-5xl font-bold text-white shadow-2xl">
                  {profile.avatarUrl ? <img src={resolveProfileImageUrl(profile.avatarUrl)} alt="" className="h-full w-full object-cover" /> : profile.displayName.slice(0, 2).toUpperCase()}
                </div>
                <div className="min-w-0 flex-1">
                  <div className="flex flex-col gap-4 xl:flex-row xl:items-end xl:justify-between">
                    <div className="text-center md:text-left">
                      <h1 className="font-heading text-2xl font-bold leading-tight text-text sm:text-3xl">{profile.displayName}</h1>
                      {profile.bio && <p className="mt-2 max-w-xl whitespace-pre-line text-[14px] leading-relaxed text-text">{profile.bio}</p>}
                      <div className="mt-2.5 flex flex-wrap items-center justify-center gap-2 text-[14px] text-text-muted md:justify-start">
                        <Link to={`/profile/${profile.userId}/friends?tab=followers`} className="text-text-muted hover:underline"><strong className="font-semibold text-text">{profile.followerCount.toLocaleString()}</strong> {t('followers')}</Link>
                        <span className="font-bold text-text-light">•</span>
                        <span><strong className="font-semibold text-text">{postsTotal.toLocaleString()}</strong> {t('posts').toLowerCase()}</span>
                        {mutualFriendCount > 0 && <><span className="font-bold text-text-light">•</span><Link to={`/profile/${profile.userId}/friends?tab=mutual`} className="font-semibold text-primary hover:underline">{formatNumber(mutualFriendCount)} {t('mutualFriends')}</Link></>}
                      </div>
                      {(profile.currentCity || profile.education || profile.workplace) && <p className="mt-2 flex flex-wrap items-center justify-center gap-x-2 gap-y-1 text-sm text-text-muted md:justify-start"><span>{profile.currentCity ? `⌖ ${profile.currentCity}` : null}</span>{profile.education && <span>· {profile.education}</span>}{profile.workplace && <span>· {profile.workplace}</span>}</p>}
                    </div>
                    <div className="flex flex-wrap items-center justify-center gap-2.5 md:justify-start">
                      {renderRelationshipAction()}
                      {profile.isFollowing !== null && (
                        <button type="button" onClick={() => void updateFollow()} disabled={isUpdating} className="rounded-lg border border-border bg-surface-2 px-4 py-2 text-sm font-semibold text-text transition-colors hover:bg-surface-hover disabled:opacity-60">
                          {profile.isFollowing ? t('following') : t('follow')}
                        </button>
                      )}
                      <PostActionsMenu key={userId} label={t('moreOptions')} icon={<span aria-hidden="true" className="text-xl leading-none">⋯</span>}>
                        <button role="menuitem" type="button" onClick={() => void blockProfile()} disabled={isUpdating} className="w-full rounded-lg px-3 py-2 text-left text-sm font-medium text-text hover:bg-surface-2 disabled:opacity-60">{t('block')}</button>
                        <ReportButton role="menuitem" targetType="user" targetId={userId} className="w-full rounded-lg px-3 py-2 text-left text-sm font-medium text-text hover:bg-surface-2 disabled:opacity-60" />
                      </PostActionsMenu>
                    </div>
                  </div>
                </div>
              </div>
              <div className="mt-2 border-t border-border" />
              <div className="flex items-center gap-1 overflow-x-auto pt-1">
                <span className="relative whitespace-nowrap px-4 py-3.5 text-[15px] font-semibold text-primary">{t('posts')}<span className="absolute bottom-0 left-0 right-0 h-[3px] rounded-t-sm bg-primary" /></span>
                <Link to={`/profile/${profile.userId}/friends`} className="whitespace-nowrap rounded-lg px-4 py-3.5 text-[15px] font-semibold text-text-muted no-underline hover:bg-surface-2 hover:text-text">{t('friends')}</Link>
                <Link to={`/photos?userId=${profile.userId}`} className="whitespace-nowrap rounded-lg px-4 py-3.5 text-[15px] font-semibold text-text-muted no-underline hover:bg-surface-2 hover:text-text">{t('photos')}</Link>
              </div>
            </div>
          </section>

          <main className="mx-auto grid max-w-[1120px] grid-cols-1 items-start gap-4 px-4 py-5 sm:px-8 lg:grid-cols-12">
            <aside className="flex flex-col gap-4 lg:col-span-5 xl:col-span-4">
              <section className="flex flex-col gap-3.5 rounded-xl border border-border bg-surface p-4 card-shadow">
                <h2 className="font-heading text-[18px] font-bold text-text">Thông tin công khai</h2>
                {profile.bio && <p className="whitespace-pre-wrap text-center text-[14px] leading-relaxed text-text">{profile.bio}</p>}
                {(profile.currentCity || profile.hometown || profile.workplace || profile.education || birthday || profile.website || friendCount !== null) ? <div className="flex flex-col gap-3 border-t border-border pt-3 text-sm text-text">
                  {profile.currentCity && <p>📍 Sống tại <strong>{profile.currentCity}</strong></p>}
                  {profile.hometown && <p>🏠 Đến từ <strong>{profile.hometown}</strong></p>}
                  {profile.workplace && <p>💼 Làm việc tại <strong>{profile.workplace}</strong></p>}
                  {profile.education && <p>🎓 Học tại <strong>{profile.education}</strong></p>}
                  {birthday && <p><span aria-hidden="true">🎂</span> {t('dateOfBirth')} <strong>{birthday}</strong></p>}
                  {friendCount !== null && <p><span aria-hidden="true">👥</span> <strong>{formatNumber(friendCount)}</strong> {t('friendsCount')}</p>}
                  {profile.website && <a href={profile.website} target="_blank" rel="noopener noreferrer" className="break-all text-primary hover:underline">🔗 {profile.website}</a>}
                </div> : <p className="text-sm text-text-muted">Chưa có thông tin công khai.</p>}
                <div className="flex flex-wrap gap-x-3 gap-y-1 border-t border-border pt-3 text-sm text-text-muted">
                  <Link to={`/profile/${profile.userId}/friends?tab=followers`} className="text-text-muted hover:underline"><strong className="text-text">{profile.followerCount.toLocaleString()}</strong> {t('followers')}</Link>
                  <Link to={`/profile/${profile.userId}/friends?tab=following`} className="text-text-muted hover:underline"><strong className="text-text">{profile.followingCount.toLocaleString()}</strong> {t('followingCount')}</Link>
                  {profile.isFollowedBy && <span>{t('followsYou')}</span>}
                </div>
              </section>
              {canShowAudienceDetails && (
                <section className="flex flex-col gap-3 rounded-xl border border-border bg-surface p-4 card-shadow">
                  <div className="flex flex-wrap items-center justify-between gap-2">
                    <h2 className="font-heading text-[18px] font-bold text-text">{t('photos')}</h2>
                    <Link to={`/photos?userId=${profile.userId}`} className="text-sm font-medium text-primary hover:underline">{t('seeAllPhotos')}</Link>
                  </div>
                  {photos === null ? <p className="text-sm text-text-muted">{t('loadingPhotos')}</p>
                    : photos.length === 0 ? <p className="text-sm text-text-muted">{t('noPhotosPosted')}</p>
                    : <div className="grid grid-cols-3 gap-2">
                        {photos.map((photo) => <img key={photo.mediaId} src={photo.url} alt="" loading="lazy" className="aspect-square w-full rounded-lg object-cover" />)}
                      </div>}
                </section>
              )}
              {canShowAudienceDetails && visibleFriends && visibleFriends.items.length > 0 && (
                <section className="rounded-xl border border-border bg-surface p-4 card-shadow">
                  <div className="mb-3 flex flex-wrap items-center justify-between gap-2">
                    <h2 className="font-heading text-[18px] font-bold text-text">{t('friends')}</h2>
                    <Link to={`/profile/${profile.userId}/friends`} className="text-sm font-medium text-primary hover:underline">{t('seeAllFriends')}</Link>
                  </div>
                  <div className="grid grid-cols-3 gap-2">
                    {visibleFriends.items.map(({ userId: friendId, profile: friend }) => (
                      <Link key={friendId} to={`/profile/${friendId}`} className="group min-w-0 text-center text-xs font-medium text-text">
                        <div className="mb-1.5 grid aspect-square w-full place-items-center overflow-hidden rounded-lg bg-primary text-base font-bold text-white">
                          {friend?.avatarUrl
                            ? <img src={resolveProfileImageUrl(friend.avatarUrl)} alt="" loading="lazy" className="h-full w-full object-cover" />
                            : <span aria-hidden="true">{friend?.displayName.slice(0, 2).toUpperCase() || '?'}</span>}
                        </div>
                        <span className="block truncate group-hover:underline">{friend?.displayName || t('user')}</span>
                      </Link>
                    ))}
                  </div>
                </section>
              )}
            </aside>

            <section className="flex flex-col gap-3 lg:col-span-7 xl:col-span-8">
              <div className="flex items-center justify-between rounded-xl border border-border bg-surface px-4 py-3.5 card-shadow"><h2 className="font-heading text-[17px] font-bold text-text">{t('posts')}</h2><Link to={`/photos?userId=${profile.userId}`} className="text-sm font-medium text-primary no-underline hover:underline">{t('photos')}</Link></div>
              {posts.length === 0 && <p className="rounded-xl border border-border bg-surface p-4 text-sm text-text-muted">{t('noVisiblePosts')}</p>}
              {posts.map((post) => (
                <LivePostCard
                  key={post.id}
                  post={post}
                  author={profile}
                  currentUserId={session!.user.id}
                  onPostUpdated={(updatedPost) => setPosts((currentPosts) => currentPosts
                    .map((item) => item.id === updatedPost.id ? updatedPost : item)
                    .sort((left, right) => Number(right.isPinned) - Number(left.isPinned)))}
                  onPostDeleted={(postId) => setPosts((currentPosts) => currentPosts.filter((item) => item.id !== postId))}
                />
              ))}
              <PaginationControls hasMore={postsOffset < postsTotal} isLoading={isLoadingMorePosts} error={postsPageError} label={t('loadMorePosts')} onLoadMore={() => void loadMorePosts()} />
            </section>
          </main>
        </>
      )}
    </div>
  )
}
