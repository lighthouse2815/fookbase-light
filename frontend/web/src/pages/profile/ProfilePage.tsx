import { useCallback, useEffect, useRef, useState } from 'react'
import { useQuery, useQueryClient } from '@tanstack/react-query'
import { Link, useSearchParams } from 'react-router-dom'
import { ApiError } from '../../api/client'
import { friendsApi } from '../../api/friends'
import type { BlockedUser, Friend, FriendRequest, FriendSuggestion, PagedResponse } from '../../api/friends'
import { mediaApi } from '../../api/media'
import { postsApi } from '../../api/posts'
import type { Post as ApiPost } from '../../api/posts'
import { privacyApi } from '../../api/privacy'
import { resolveProfileImageUrl, usersApi } from '../../api/users'
import type { CurrentUserProfile, UserProfile } from '../../api/users'
import { useAuth } from '../../auth/useAuth'
import { formatNumber } from '../../shared/formatNumber'
import { usePreferences } from '../../preferences'
import PaginationControls from '../../shared/components/PaginationControls'
import LivePostCard from '../feed/components/LivePostCard'
import NewPostBox from '../feed/components/NewPostBox'
import { Mascot } from 'page-mascot'
import ProfileEditor, { type ProfileEditorView } from './ProfileEditor'
import RelationshipDirectory from './RelationshipDirectory'

type ProfileTab = 'posts' | 'about' | 'friends' | 'photos'

interface ProfilePhoto {
  mediaId: string
  postId: string
  url: string
}

const emptyFriendPage: PagedResponse<Friend> = {
  items: [],
  offset: 0,
  limit: 100,
  total: 0,
}

function getInitials(profile: Pick<UserProfile, 'displayName'> | null | undefined) {
  if (!profile) return '?'

  return profile.displayName
    .split(' ')
    .filter(Boolean)
    .slice(0, 2)
    .map((part) => part[0])
    .join('')
    .toUpperCase()
}

function getProfileName(profile: Pick<UserProfile, 'displayName'> | null | undefined, userId: string) {
  return profile?.displayName || `User ${userId.slice(0, 8)}`
}

export default function ProfilePage() {
  const { session } = useAuth()
  const queryClient = useQueryClient()
  const { language, t } = usePreferences()
  const locale = language === 'vi' ? 'vi-VN' : 'en-US'
  const tabs: { id: ProfileTab; label: string }[] = [
    { id: 'posts', label: t('posts') }, { id: 'about', label: t('about') },
    { id: 'friends', label: t('friends') }, { id: 'photos', label: t('photos') },
  ]
  const [params, setParams] = useSearchParams()
  const tab = tabs.find((item) => item.id === params.get('section'))?.id ?? 'posts'
  const setTab = (id: ProfileTab) => {
    const next = new URLSearchParams(params)
    if (id === 'posts') next.delete('section')
    else next.set('section', id)
    if (id !== 'friends') next.delete('tab')
    setParams(next, { preventScrollReset: true })
  }
  const [friends, setFriends] = useState<PagedResponse<Friend>>(emptyFriendPage)
  const [incomingRequests, setIncomingRequests] = useState<FriendRequest[]>([])
  const [outgoingRequests, setOutgoingRequests] = useState<FriendRequest[]>([])
  const [blockedUsers, setBlockedUsers] = useState<BlockedUser[]>([])
  const [friendSuggestions, setFriendSuggestions] = useState<FriendSuggestion[]>([])
  const [blockedProfiles, setBlockedProfiles] = useState<Record<string, UserProfile>>({})
  const [isRelationshipsLoading, setIsRelationshipsLoading] = useState(true)
  const [isSuggestionsLoading, setIsSuggestionsLoading] = useState(false)
  const [relationshipError, setRelationshipError] = useState<string | null>(null)
  const [suggestionsError, setSuggestionsError] = useState<string | null>(null)
  const [actionId, setActionId] = useState<string | null>(null)
  const [profile, setProfile] = useState<CurrentUserProfile | null>(null)
  const [profileError, setProfileError] = useState<string | null>(null)
  const [profilePosts, setProfilePosts] = useState<ApiPost[]>([])
  const [profilePostsTotal, setProfilePostsTotal] = useState(0)
  const [photos, setPhotos] = useState<ProfilePhoto[]>([])
  const [isPhotosLoading, setIsPhotosLoading] = useState(true)
  const [isProfilePostsLoading, setIsProfilePostsLoading] = useState(true)
  const [isLoadingMoreProfilePosts, setIsLoadingMoreProfilePosts] = useState(false)
  const [profilePostsPageError, setProfilePostsPageError] = useState<string | null>(null)
  const [profileEditorView, setProfileEditorView] = useState<ProfileEditorView | null>(null)
  const [profilePhotoError, setProfilePhotoError] = useState<string | null>(null)
  const [profileMediaUpload, setProfileMediaUpload] = useState<{ kind: 'avatar' | 'cover'; progress: number } | null>(null)
  const privacy = useQuery({
    queryKey: ['privacy', 'current'],
    queryFn: ({ signal }) => privacyApi.get({ signal, cache: 'no-store' }),
    staleTime: 0,
  })
  const avatarInputRef = useRef<HTMLInputElement>(null)
  const coverInputRef = useRef<HTMLInputElement>(null)
  const isMountedRef = useRef(false)
  const suggestionRequestGenerationRef = useRef(0)
  const suggestionAbortControllerRef = useRef<AbortController | null>(null)
  const displayName = profile?.displayName ?? ''
  const initials = displayName.slice(0, 2).toUpperCase() || '?'
  const bio = profile?.bio ?? ''
  const location = profile?.currentCity ?? t('notSet')
  const joinedDate = profile ? new Date(profile.createdAt).toLocaleDateString(locale) : '—'
  const dateOfBirth = profile?.dateOfBirth
    ? new Date(profile.dateOfBirth).toLocaleDateString(locale, { timeZone: 'UTC' })
    : null
  const profilePrivacy = privacy.isSuccess && privacy.fetchStatus === 'idle' ? privacy.data : null
  const friendListVisibility = profilePrivacy?.friendListVisibility
  const showFriendList = friendListVisibility === 'public' || friendListVisibility === 'friends'
  const showFriendCount = showFriendList && !isRelationshipsLoading && !relationshipError
  const showBirthday = profilePrivacy?.birthdayVisibility === 'public' || profilePrivacy?.birthdayVisibility === 'friends'

  const loadProfilePosts = useCallback(async (
    userId: string,
    offset = 0,
    append = false,
  ) => {
    if (append) {
      setIsLoadingMoreProfilePosts(true)
      setProfilePostsPageError(null)
    } else {
      setIsProfilePostsLoading(true)
      setProfilePostsPageError(null)
    }

    try {
      const page = await postsApi.getByUser(userId, offset)
      setProfilePosts((currentPosts) => append
        ? [...currentPosts, ...page.items.filter((post) => !currentPosts.some((item) => item.id === post.id))]
        : page.items)
      setProfilePostsTotal(page.total)
    } catch (error) {
      setProfilePostsPageError(error instanceof ApiError ? error.message : t('unableLoadPosts'))
    } finally {
      if (append) {
        setIsLoadingMoreProfilePosts(false)
      } else {
        setIsProfilePostsLoading(false)
      }
    }
  }, [t])

  const loadProfilePhotos = useCallback(async (userId: string) => {
    setIsPhotosLoading(true)

    try {
      const page = await postsApi.getByUser(userId, 0, 100)
      const mediaItems = page.items.flatMap((post) => post.mediaIds.map((mediaId) => ({ postId: post.id, mediaId })))
      const results = await Promise.allSettled(
        mediaItems.map((item) => postsApi.getMediaAccess(item.postId, item.mediaId)),
      )
      setPhotos(results.flatMap((result, index) => (
        result.status === 'fulfilled' && result.value.mediaType === 'image'
          ? [{ ...mediaItems[index], url: result.value.url }]
          : []
      )))
    } catch {
      setPhotos([])
    } finally {
      setIsPhotosLoading(false)
    }
  }, [])

  const loadCurrentProfile = useCallback(async () => {
    try {
      const currentProfile = await usersApi.getCurrent()
      setProfile(currentProfile)
      await Promise.all([
        loadProfilePosts(currentProfile.userId),
        loadProfilePhotos(currentProfile.userId),
      ])
    } catch (error) {
      setProfileError(error instanceof ApiError ? error.message : t('unableLoadProfile'))
      setIsProfilePostsLoading(false)
    }
  }, [loadProfilePhotos, loadProfilePosts, t])

  const loadRelationships = useCallback(async (showLoading = true) => {
    if (showLoading) {
      setIsRelationshipsLoading(true)
      setRelationshipError(null)
    }

    try {
      const [friendsPage, incomingPage, outgoingPage, blockedPage] = await Promise.all([
        friendsApi.getFriends(0, 20),
        friendsApi.getIncomingRequests(),
        friendsApi.getOutgoingRequests(),
        friendsApi.getBlockedUsers(),
      ])
      const profileIds = [...new Set(blockedPage.items.map((blockedUser) => blockedUser.userId))]
      const profileResults = await Promise.allSettled(
        profileIds.map((userId) => usersApi.getById(userId)),
      )
      const profiles: Record<string, UserProfile> = {}

      profileResults.forEach((result, index) => {
        if (result.status === 'fulfilled') {
          profiles[profileIds[index]] = result.value
        }
      })

      setFriends(friendsPage)
      setIncomingRequests(incomingPage.items)
      setOutgoingRequests(outgoingPage.items)
      setBlockedUsers(blockedPage.items)
      setBlockedProfiles(profiles)
    } catch (error) {
      setRelationshipError(
        error instanceof ApiError ? error.message : t('unableLoadFriends'),
      )
    } finally {
      setIsRelationshipsLoading(false)
    }
  }, [t])

  const cancelPendingSuggestionLoad = useCallback(() => {
    suggestionRequestGenerationRef.current += 1
    suggestionAbortControllerRef.current?.abort()
    suggestionAbortControllerRef.current = null
    if (isMountedRef.current) setIsSuggestionsLoading(false)
  }, [])

  const loadFriendSuggestions = useCallback(async () => {
    cancelPendingSuggestionLoad()
    const requestGeneration = ++suggestionRequestGenerationRef.current
    const controller = new AbortController()
    suggestionAbortControllerRef.current = controller
    if (isMountedRef.current) {
      setIsSuggestionsLoading(true)
      setSuggestionsError(null)
    }

    try {
      const page = await friendsApi.getSuggestions(undefined, 12, { signal: controller.signal })
      if (isMountedRef.current && requestGeneration === suggestionRequestGenerationRef.current) {
        setFriendSuggestions(page.items)
      }
    } catch (error) {
      if (isMountedRef.current && requestGeneration === suggestionRequestGenerationRef.current && !controller.signal.aborted) {
        setSuggestionsError(error instanceof ApiError ? error.message : t('unableLoadFriends'))
      }
    } finally {
      if (isMountedRef.current && requestGeneration === suggestionRequestGenerationRef.current) {
        suggestionAbortControllerRef.current = null
        setIsSuggestionsLoading(false)
      }
    }
  }, [cancelPendingSuggestionLoad, t])

  useEffect(() => {
    isMountedRef.current = true

    return () => {
      isMountedRef.current = false
      suggestionRequestGenerationRef.current += 1
      suggestionAbortControllerRef.current?.abort()
      suggestionAbortControllerRef.current = null
    }
  }, [])

  useEffect(() => {
    const timeoutId = window.setTimeout(() => {
      void loadRelationships(false)
    }, 0)

    return () => window.clearTimeout(timeoutId)
  }, [loadRelationships])

  useEffect(() => {
    const timeoutId = window.setTimeout(() => {
      void loadCurrentProfile()
    }, 0)

    return () => window.clearTimeout(timeoutId)
  }, [loadCurrentProfile])

  useEffect(() => {
    if (tab !== 'friends') return

    const timeoutId = window.setTimeout(() => {
      void loadFriendSuggestions()
    }, 0)

    return () => window.clearTimeout(timeoutId)
  }, [loadFriendSuggestions, tab])

  const runRelationshipAction = async (id: string, action: () => Promise<unknown>) => {
    setActionId(id)
    setRelationshipError(null)

    try {
      await action()
      void queryClient.invalidateQueries({ queryKey: ['relationship-directory'] })
      await loadRelationships()
    } catch (error) {
      setRelationshipError(
        error instanceof ApiError ? error.message : t('unableUpdateRelationship'),
      )
    } finally {
      setActionId(null)
    }
  }

  const addSuggestedFriend = async (suggestion: FriendSuggestion) => {
    const id = `suggestion-friend-${suggestion.profile.userId}`
    cancelPendingSuggestionLoad()
    setActionId(id)
    setRelationshipError(null)
    setSuggestionsError(null)

    try {
      await friendsApi.sendRequest(suggestion.profile.userId)
      if (isMountedRef.current) {
        cancelPendingSuggestionLoad()
        setFriendSuggestions((current) => current.filter((item) => item.profile.userId !== suggestion.profile.userId))
      }
    } catch (error) {
      if (isMountedRef.current) setRelationshipError(error instanceof ApiError ? error.message : t('unableUpdateRelationship'))
    } finally {
      if (isMountedRef.current) setActionId(null)
    }
  }

  const toggleSuggestedFollow = async (suggestion: FriendSuggestion) => {
    const id = `suggestion-follow-${suggestion.profile.userId}`
    cancelPendingSuggestionLoad()
    setActionId(id)
    setRelationshipError(null)
    setSuggestionsError(null)

    try {
      if (suggestion.isFollowing) {
        await usersApi.unfollow(suggestion.profile.userId)
      } else {
        await usersApi.follow(suggestion.profile.userId)
      }
      void queryClient.invalidateQueries({ queryKey: ['relationship-directory'] })
      if (isMountedRef.current) {
        cancelPendingSuggestionLoad()
        setFriendSuggestions((current) => current.map((item) => item.profile.userId === suggestion.profile.userId
          ? { ...item, isFollowing: !item.isFollowing }
          : item))
      }
    } catch (error) {
      if (isMountedRef.current) setRelationshipError(error instanceof ApiError ? error.message : t('unableUpdateRelationship'))
    } finally {
      if (isMountedRef.current) setActionId(null)
    }
  }

  const removeSuggestedFriend = (userId: string) => {
    cancelPendingSuggestionLoad()
    setSuggestionsError(null)
    setFriendSuggestions((current) => current.filter((item) => item.profile.userId !== userId))
  }

  const openProfileEditor = (view: ProfileEditorView) => {
    setProfilePhotoError(null)
    setProfileEditorView(view)
  }

  const createProfilePost = async (
    content: string,
    files: readonly File[],
    onUploadProgress: (progress: number) => void,
    privacy: 'public' | 'friends' | 'onlyMe',
    textBackground: string | null,
  ) => {
    const mediaIds = await mediaApi.uploadFiles(files, onUploadProgress)
    const post = await postsApi.create({ content, privacy, mediaIds, textBackground })
    setProfilePosts((currentPosts) => [post, ...currentPosts])
    setProfilePostsTotal((currentTotal) => currentTotal + 1)
    if (profile) void loadProfilePhotos(profile.userId)
  }

  const uploadProfileMedia = async (kind: 'avatar' | 'cover', file: File) => {
    if (!profile || profileMediaUpload) return

    const allowedTypes = ['image/jpeg', 'image/png', 'image/webp']
    if (!allowedTypes.includes(file.type) || file.size > 20 * 1024 * 1024) {
      setProfilePhotoError(t('invalidProfilePhoto'))
      return
    }

    setProfilePhotoError(null)
    setProfileMediaUpload({ kind, progress: 0 })

    try {
      const mediaId = await mediaApi.uploadFile(file, (progress) => {
        setProfileMediaUpload({ kind, progress })
      })
      const updatedProfile = kind === 'avatar'
        ? await usersApi.updateAvatar(mediaId)
        : await usersApi.updateCover(mediaId)
      setProfile(updatedProfile)
      await Promise.all([
        loadProfilePosts(updatedProfile.userId),
        loadProfilePhotos(updatedProfile.userId),
      ])
    } catch (error) {
      setProfilePhotoError(error instanceof ApiError ? error.message : t('unableUpdateProfilePhoto'))
    } finally {
      setProfileMediaUpload(null)
    }
  }

  const selectProfileMedia = (kind: 'avatar' | 'cover', event: React.ChangeEvent<HTMLInputElement>) => {
    const file = event.target.files?.[0]
    event.target.value = ''
    if (file) void uploadProfileMedia(kind, file)
  }

  return (
    <div className="min-h-screen bg-bg" style={{ animation: 'fade-in 0.25s ease both' }}>
      <input ref={avatarInputRef} type="file" accept="image/jpeg,image/png,image/webp" className="hidden" onChange={(event) => selectProfileMedia('avatar', event)} />
      <input ref={coverInputRef} type="file" accept="image/jpeg,image/png,image/webp" className="hidden" onChange={(event) => selectProfileMedia('cover', event)} />
      {profile && profileEditorView && (
        <ProfileEditor
          profile={profile}
          initials={initials}
          initialView={profileEditorView}
          uploading={profileMediaUpload}
          photoError={profilePhotoError}
          onChoosePhoto={(kind) => (kind === 'avatar' ? avatarInputRef : coverInputRef).current?.click()}
          onProfileUpdated={setProfile}
          onClose={() => setProfileEditorView(null)}
        />
      )}
      {/* ── Top Section: Cover + Header + Tabs ─────────────────────── */}
      <div className="bg-surface border-b border-border shadow-sm">
        {/* 1. Cover photo area: Full-width dark gradient banner */}
        <div className="relative mx-auto h-[280px] w-full max-w-[1120px] sm:h-[320px] md:h-[380px]">
          <div className="absolute inset-0 overflow-hidden rounded-b-2xl bg-gradient-to-b from-surface-3 via-surface-2 to-surface-3">
            {profile?.coverUrl && <img src={resolveProfileImageUrl(profile.coverUrl)} alt="" className="absolute inset-0 h-full w-full object-cover" />}
            {/* Subtle dark texture overlay */}
            <div className="absolute inset-0 opacity-20 bg-[radial-gradient(#3e4042_1px,transparent_1px)] [background-size:16px_16px]" />
            <div className="absolute inset-0 bg-gradient-to-t from-surface/50 via-transparent to-transparent" />
          </div>

          {/* Edit cover photo button */}
          <button
            type="button"
            onClick={() => coverInputRef.current?.click()}
            disabled={profileMediaUpload !== null}
            className="absolute right-4 sm:right-8 bottom-4 px-3.5 py-1.5 rounded-lg bg-surface/85 hover:bg-surface
                       text-text text-[13px] font-semibold flex items-center gap-2
                       border border-border/60 transition-colors cursor-pointer shadow-md backdrop-blur-sm z-10 disabled:opacity-60"
          >
            <span>📷</span>
            <span className="hidden sm:inline">{profileMediaUpload?.kind === 'cover' ? `${t('uploading')} ${profileMediaUpload.progress}%` : t('editCoverPhoto')}</span>
          </button>
        </div>

        {/* 3. Below cover: Profile info section */}
        <div className="mx-auto max-w-[1120px] px-4 sm:px-8">
          <div className="flex flex-col items-center gap-4 pb-4 pt-4 md:flex-row md:items-center">
            <div className="relative shrink-0 group">
              <div className="w-[168px] h-[168px] rounded-full flex items-center justify-center text-5xl font-bold text-white border-4 border-surface shadow-2xl bg-primary">
                {profile?.avatarUrl ? <img src={resolveProfileImageUrl(profile.avatarUrl)} alt="" className="w-full h-full rounded-full object-cover" /> : initials}
              </div>
              <button
                type="button"
                title={t('updateProfilePicture')}
                onClick={() => avatarInputRef.current?.click()}
                disabled={profileMediaUpload !== null}
                className="absolute bottom-2 right-2 w-9 h-9 rounded-full bg-surface-2 hover:bg-surface-hover flex items-center justify-center text-text border border-border cursor-pointer shadow-md transition-colors text-sm disabled:opacity-60"
              >
                {profileMediaUpload?.kind === 'avatar' ? `${profileMediaUpload.progress}%` : '📷'}
              </button>
            </div>

            <div className="min-w-0 flex-1">
              <div className="flex flex-col gap-4 xl:flex-row xl:items-end xl:justify-between">
                {/* User Details */}
                <div className="flex flex-col items-center md:items-start text-center md:text-left">
                  {/* Name & Badges */}
                  <div className="flex flex-wrap items-center justify-center md:justify-start gap-2.5">
                    <h1 className="font-heading font-bold text-2xl sm:text-3xl text-text leading-tight">
                      {displayName}
                    </h1>
                    <Mascot
                      directions="/mascots/glasses-directions.webp"
                      reactions="/mascots/glasses-reactions.webp"
                      size={52}
                      label="Profile mascot"
                      className="shrink-0"
                    />
                  </div>

                  {/* Bio text */}
                  <p className="text-[14px] text-text mt-2 max-w-xl leading-relaxed whitespace-pre-line">
                    {bio}
                  </p>

                  {/* Stats row: followers, following, posts - inline with dot separators */}
                  <div className="flex flex-wrap items-center justify-center md:justify-start gap-2 text-[14px] text-text-muted mt-2.5">
                    {showFriendCount && <>
                      <span><strong className="font-semibold text-text">{formatNumber(friends.total)}</strong> {t('friendsCount')}</span>
                      <span className="text-text-light font-bold">•</span>
                    </>}
                    <span>
                      <strong className="font-semibold text-text">{formatNumber(profilePostsTotal)}</strong> {t('posts').toLowerCase()}
                    </span>
                  </div>
                  {(profile?.currentCity || profile?.education || profile?.workplace) && <p className="mt-2 flex flex-wrap items-center justify-center gap-x-2 gap-y-1 text-sm text-text-muted md:justify-start"><span>{profile.currentCity ? `⌖ ${profile.currentCity}` : null}</span>{profile.education && <span>· {profile.education}</span>}{profile.workplace && <span>· {profile.workplace}</span>}</p>}
                </div>

                {/* Action buttons */}
                <div className="flex flex-wrap items-center justify-center md:justify-start gap-2.5 shrink-0 xl:mt-0">
                  <button
                    type="button"
                    onClick={() => setTab('posts')}
                    className="px-4 py-2 bg-primary hover:bg-primary-dark text-white rounded-lg font-semibold text-sm flex items-center gap-1.5 transition-colors cursor-pointer border-none shadow-sm"
                  >
                    <span>＋</span>
                    <span>Thêm vào tin</span>
                  </button>

                  {/* Edit profile button: bg-surface-2 text-text rounded-lg, not a pill button */}
                  <button
                    type="button"
                    onClick={() => openProfileEditor('overview')}
                    disabled={!profile || profileMediaUpload !== null}
                    className="px-4 py-2 bg-surface-2 hover:bg-surface-hover text-text rounded-lg font-semibold text-sm flex items-center gap-1.5 transition-colors cursor-pointer border border-border disabled:opacity-60"
                  >
                    <span>✎</span>
                    <span>{t('editProfile')}</span>
                  </button>
                </div>
              </div>
            </div>
          </div>

          {profileError && <p className="mb-3 rounded-lg bg-[#e41e3f]/10 border border-[#e41e3f]/40 px-3 py-2 text-sm text-[#ff8a9b]">{profileError}</p>}
          {!profileEditorView && profilePhotoError && <p role="alert" className="mb-3 rounded-lg bg-danger/10 px-3 py-2 text-sm text-danger">{profilePhotoError}</p>}

          {/* 4. Tabs below: Posts | About | Friends | Photos */}
          <div className="border-t border-border mt-2" />
          <div className="grid grid-cols-2 items-center gap-1 pt-1 sm:flex">
            {tabs.map((item) => {
              const isActive = tab === item.id
              return (
                <button
                  key={item.id}
                  type="button"
                  onClick={() => setTab(item.id)}
                  className={[
                    'px-4 py-3.5 text-[15px] font-semibold transition-all duration-150 cursor-pointer relative border-none bg-transparent whitespace-nowrap',
                    isActive
                      ? 'text-primary'
                      : 'text-text-muted hover:text-text hover:bg-surface-2/60 rounded-lg',
                  ].join(' ')}
                >
                  {item.label}
                  {isActive && (
                    <span className="absolute bottom-0 left-0 right-0 h-[3px] bg-primary rounded-t-sm" />
                  )}
                </button>
              )
            })}
          </div>
        </div>
      </div>

      {/* ── Body: Two-column layout below tabs ─────────────────────── */}
      <div className="mx-auto max-w-[1120px] px-4 py-5 sm:px-8">
        {tab === 'posts' && (
          <div className="grid grid-cols-1 lg:grid-cols-12 gap-4 items-start">
            {/* ── Left column (posts) ── */}
            <div className="order-2 lg:order-2 lg:col-span-7 xl:col-span-7 2xl:col-span-8 flex flex-col gap-4">
              <NewPostBox onPost={createProfilePost} />

              {/* Manage posts header */}
              <div className="bg-surface rounded-xl card-shadow border border-border p-3.5 px-4 flex items-center justify-between">
                <h2 className="font-heading font-bold text-[17px] text-text">{t('posts')}</h2>
                <div className="flex items-center gap-2">
                  <button
                    type="button"
                    className="px-3 py-1.5 bg-surface-2 hover:bg-surface-hover text-text text-xs font-semibold rounded-lg transition-colors cursor-pointer border-none flex items-center gap-1.5"
                  >
                    <span>⚙️</span>
                    <span>{t('managePosts')}</span>
                  </button>
                </div>
              </div>

              <div className="flex flex-col gap-3">
                {isProfilePostsLoading && <p className="text-sm text-text-muted">{t('loadingPosts')}</p>}
                {!isProfilePostsLoading && profilePosts.length === 0 && <p className="text-center text-sm text-text-muted">{t('noPostsYet')}</p>}
                {profile && profilePosts.map((post) => (
                  <LivePostCard
                    key={post.id}
                    post={post}
                    author={profile}
                    currentUserId={session!.user.id}
                    allowProfilePin
                    onPostUpdated={(updatedPost) => setProfilePosts((currentPosts) => currentPosts
                      .map((item) => item.id === updatedPost.id
                        ? updatedPost
                        : updatedPost.isPinned && item.authorUserId === updatedPost.authorUserId
                          ? { ...item, isPinned: false }
                          : item)
                      .sort((left, right) => Number(right.isPinned) - Number(left.isPinned)))}
                    onPostDeleted={(postId) => {
                      setProfilePosts((currentPosts) => currentPosts.filter((item) => item.id !== postId))
                      setProfilePostsTotal((currentTotal) => Math.max(0, currentTotal - 1))
                    }}
                  />
                ))}
                {profile && <PaginationControls hasMore={profilePosts.length < profilePostsTotal} isLoading={isLoadingMoreProfilePosts} error={profilePostsPageError} label={t('loadMorePosts')} onLoadMore={() => void loadProfilePosts(profile.userId, profilePosts.length, true)} />}
              </div>
            </div>

            {/* ── Right column (Intro card with bio, location, join date) ── */}
            <div className="order-1 lg:order-1 lg:col-span-5 xl:col-span-5 2xl:col-span-4 flex flex-col gap-4">
              {/* 6. Intro Card */}
              <div className="bg-surface rounded-xl card-shadow border border-border p-4 flex flex-col gap-3.5">
                <h2 className="font-heading font-bold text-[18px] text-text">{t('intro')}</h2>

                {/* Bio text */}
                <p className="text-[14px] text-text text-center py-0.5 leading-relaxed whitespace-pre-wrap">
                  {bio || t('noBioYet')}
                </p>
                <button
                  type="button"
                  onClick={() => openProfileEditor('bio')}
                  disabled={!profile || profileMediaUpload !== null}
                  className="w-full py-2 px-3 bg-surface-2 hover:bg-surface-hover text-text text-sm font-semibold rounded-lg transition-colors cursor-pointer border-none disabled:opacity-60"
                >
                  {t('editBio')}
                </button>

                <div className="border-t border-border my-0.5" />

                {/* Details */}
                <div className="flex flex-col gap-3 text-sm">
                  <div className="flex items-center gap-3 text-text">
                    <span className="text-text-muted text-base shrink-0">📍</span>
                    <span>{t('livesIn')} <strong className="font-semibold text-text">{location}</strong></span>
                  </div>
                  <div className="flex items-center gap-3 text-text">
                    <span className="text-text-muted text-base shrink-0">📅</span>
                    <span>{t('joined')} <strong className="font-semibold text-text">{joinedDate}</strong></span>
                  </div>
                  {showFriendCount && <div className="flex items-center gap-3 text-text">
                    <span aria-hidden="true" className="text-base shrink-0">👥</span>
                    <span><strong className="font-semibold text-text">{formatNumber(friends.total)}</strong> {t('friendsCount')}</span>
                  </div>}
                  {showBirthday && dateOfBirth && <div className="flex items-center gap-3 text-text">
                    <span aria-hidden="true" className="text-base shrink-0">🎂</span>
                    <span>{t('dateOfBirth')} <strong className="font-semibold text-text">{dateOfBirth}</strong></span>
                  </div>}
                </div>

                <button
                  type="button"
                  onClick={() => openProfileEditor('details')}
                  disabled={!profile || profileMediaUpload !== null}
                  className="w-full py-2 px-3 bg-surface-2 hover:bg-surface-hover text-text text-sm font-semibold rounded-lg transition-colors cursor-pointer border-none mt-1 disabled:opacity-60"
                >
                  {t('editDetails')}
                </button>
              </div>

              {/* Photos Preview Card */}
              <div className="bg-surface rounded-xl card-shadow border border-border p-4 flex flex-col gap-3">
                <div className="flex items-center justify-between">
                  <h2 className="font-heading font-bold text-[18px] text-text">{t('photos')}</h2>
                  <button
                    type="button"
                    onClick={() => setTab('photos')}
                    className="text-primary hover:underline text-sm font-medium cursor-pointer border-none bg-transparent"
                  >
                    {t('seeAllPhotos')}
                  </button>
                </div>
                {isPhotosLoading ? <p className="text-sm text-text-muted">{t('loadingPhotos')}</p> : photos.length === 0 ? <p className="text-sm text-text-muted">{t('noPhotosPosted')}</p> : (
                  <div className="grid grid-cols-3 gap-2">
                    {photos.slice(0, 6).map((photo) => <img key={photo.mediaId} src={photo.url} alt="" className="aspect-square w-full rounded-lg object-cover" />)}
                  </div>
                )}
              </div>

              {/* Friends Preview Card */}
              <div className="bg-surface rounded-xl card-shadow border border-border p-4 flex flex-col gap-3">
                <div className="flex items-center justify-between">
                  <div>
                    <h2 className="font-heading font-bold text-[18px] text-text">{t('friends')}</h2>
                    {showFriendCount && <p className="text-xs text-text-muted">{formatNumber(friends.total)} {t('friendsCount')}</p>}
                    {friendListVisibility === 'onlyMe' && <p className="text-sm text-text-muted">{t('friendListNotPublic')}</p>}
                  </div>
                  <Link to="/profile?section=friends" preventScrollReset className="text-primary hover:underline text-sm font-medium">
                    {t('seeAllFriends')}
                  </Link>
                </div>
                {showFriendList && <div className="grid grid-cols-3 gap-2">
                  {friends.items.slice(0, 6).map((friend) => {
                    const profile = friend.profile

                    return (
                      <div key={friend.userId} className="flex flex-col items-center text-center group">
                        <div className="w-full aspect-square rounded-lg overflow-hidden flex items-center justify-center text-base font-bold text-white mb-1.5 shadow-sm transition-transform group-hover:scale-[1.02] bg-primary">
                          {profile?.avatarUrl ? (
                            <img
                              src={resolveProfileImageUrl(profile.avatarUrl)}
                              alt=""
                              className="w-full h-full object-cover"
                            />
                          ) : getInitials(profile)}
                        </div>
                        <Link to={`/profile/${friend.userId}`} className="text-[12px] font-medium text-text truncate w-full group-hover:underline no-underline">
                          {getProfileName(profile, friend.userId)}
                        </Link>
                      </div>
                    )
                  })}
                  {!isRelationshipsLoading && friends.items.length === 0 && !relationshipError && (
                    <p className="col-span-3 text-xs text-text-muted">{t('noFriendsYet')}</p>
                  )}
                </div>}
              </div>
            </div>
          </div>
        )}

        {/* ── About Tab ── */}
        {tab === 'about' && (
          <div className="bg-surface rounded-xl card-shadow border border-border p-6 flex flex-col gap-6">
            <h2 className="font-heading font-bold text-xl text-text border-b border-border pb-3">{t('about')}</h2>
            <div className="grid grid-cols-1 md:grid-cols-2 gap-6">
              <div className="flex flex-col gap-4">
                <h3 className="font-semibold text-text-muted text-xs uppercase tracking-wider">{t('overview')}</h3>
                <div className="flex items-start gap-3">
                  <span className="text-xl">📍</span>
                  <div>
                    <p className="text-sm font-semibold text-text">{t('livesIn')} {location}</p>
                    <p className="text-xs text-text-muted">{t('currentCity')}</p>
                  </div>
                </div>
                {profile?.hometown && <p className="text-sm text-text">🏠 Đến từ {profile.hometown}</p>}
                {profile?.workplace && <p className="text-sm text-text">💼 Làm việc tại {profile.workplace}</p>}
                {profile?.education && <p className="text-sm text-text">🎓 Học tại {profile.education}</p>}
                {profile?.website && <a href={profile.website} target="_blank" rel="noopener noreferrer" className="text-sm text-primary">🔗 {profile.website}</a>}
                {dateOfBirth && <p className="text-sm text-text"><span aria-hidden="true">🎂</span> {t('dateOfBirth')} <strong>{dateOfBirth}</strong></p>}
                <div className="flex items-start gap-3">
                  <span className="text-xl">📅</span>
                  <div>
                    <p className="text-sm font-semibold text-text">{t('joined')} {joinedDate}</p>
                    <p className="text-xs text-text-muted">{t('memberSince')}</p>
                  </div>
                </div>
              </div>
              <div className="flex flex-col gap-4">
                <h3 className="font-semibold text-text-muted text-xs uppercase tracking-wider">{t('bio')}</h3>
                <p className="text-sm text-text leading-relaxed whitespace-pre-line bg-surface-2 p-3.5 rounded-lg border border-border">
                  {bio || t('noBioYet')}
                </p>
              </div>
            </div>
          </div>
        )}

        {/* ── Friends Tab ── */}
        {tab === 'friends' && session && (
          <RelationshipDirectory
            userId={session.user.id}
            viewerUserId={session.user.id}
            heading="h2"
            onUnfriend={(userId) => void runRelationshipAction(userId, () => friendsApi.unfriend(userId))}
            pendingUnfriendUserId={actionId}
          />
        )}

        {tab === 'friends' && (
          <section className="mt-4 flex flex-col gap-5 rounded-xl border border-border bg-surface p-4 card-shadow sm:p-6">
            <div className="flex items-center justify-between border-b border-border pb-3">
              <h2 className="font-heading font-bold text-xl text-text">{t('manageRelationships')}</h2>
              <button
                type="button"
                onClick={() => {
                  void loadRelationships()
                  void loadFriendSuggestions()
                }}
                disabled={isRelationshipsLoading || isSuggestionsLoading}
                className="px-3 py-1.5 bg-surface-2 hover:bg-surface-hover disabled:opacity-60 text-text rounded-lg text-xs font-semibold border border-border cursor-pointer transition-colors"
              >
                {isRelationshipsLoading || isSuggestionsLoading ? t('loading') : t('refresh')}
              </button>
            </div>

            {relationshipError && (
              <div className="rounded-lg border border-[#e41e3f]/40 bg-[#e41e3f]/10 px-3 py-2 text-sm text-[#ff8a9b]">
                {relationshipError}
              </div>
            )}

            <section className="flex flex-col gap-3 border-b border-border pb-5">
              <div>
                <h3 className="font-heading font-bold text-lg text-text">{t('peopleYouMayKnow')}</h3>
                <p className="text-sm text-text-muted">{t('peopleYouMayKnowDescription')}</p>
              </div>
              {suggestionsError ? (
                <div className="flex items-center justify-between gap-3 rounded-lg border border-[#e41e3f]/40 bg-[#e41e3f]/10 px-3 py-2 text-sm text-[#ff8a9b]">
                  <span>{suggestionsError}</span>
                  <button type="button" onClick={() => void loadFriendSuggestions()} disabled={isSuggestionsLoading} className="shrink-0 border-0 bg-transparent text-xs font-semibold text-primary hover:underline disabled:opacity-60">{t('refresh')}</button>
                </div>
              ) : isSuggestionsLoading ? <p className="text-sm text-text-muted">{t('loading')}</p> : friendSuggestions.length === 0 ? <p className="text-sm text-text-muted">{t('noSuggestionsYet')}</p> : (
                <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
                  {friendSuggestions.map((suggestion) => {
                    const { profile: suggestionProfile } = suggestion
                    const isAdding = actionId === `suggestion-friend-${suggestionProfile.userId}`
                    const isFollowing = actionId === `suggestion-follow-${suggestionProfile.userId}`

                    return <article key={suggestionProfile.userId} className="flex gap-3 rounded-xl border border-border bg-surface-2/60 p-3">
                      <Link to={`/profile/${suggestionProfile.userId}`} className="h-12 w-12 shrink-0 overflow-hidden rounded-full bg-primary text-center leading-[3rem] text-sm font-bold text-white no-underline">
                        {suggestionProfile.avatarUrl ? <img src={resolveProfileImageUrl(suggestionProfile.avatarUrl)} alt="" className="h-full w-full object-cover" /> : suggestionProfile.displayName.slice(0, 2).toUpperCase()}
                      </Link>
                      <div className="min-w-0 flex-1">
                        <Link to={`/profile/${suggestionProfile.userId}`} className="block truncate text-sm font-semibold text-text no-underline hover:underline">{suggestionProfile.displayName}</Link>
                        <p className="mt-1 text-xs text-text-muted">{suggestion.mutualFriendCount} {t('mutualFriends')}</p>
                        <div className="mt-2 flex flex-wrap gap-2">
                          {suggestion.relationshipStatus === 'none' && <button type="button" onClick={() => void addSuggestedFriend(suggestion)} disabled={actionId !== null} className="rounded-md bg-primary px-2.5 py-1 text-xs font-semibold text-white disabled:opacity-60">{isAdding ? t('sending') : t('addFriend')}</button>}
                          <button type="button" onClick={() => void toggleSuggestedFollow(suggestion)} disabled={actionId !== null} className="rounded-md border border-border bg-surface px-2.5 py-1 text-xs font-semibold text-text disabled:opacity-60">{isFollowing ? t('updating') : suggestion.isFollowing ? t('following') : t('follow')}</button>
                          <button type="button" onClick={() => removeSuggestedFriend(suggestionProfile.userId)} disabled={actionId !== null} className="rounded-md border border-border bg-transparent px-2.5 py-1 text-xs font-semibold text-text-muted disabled:opacity-60">{t('remove')}</button>
                        </div>
                      </div>
                    </article>
                  })}
                </div>
              )}
            </section>

            {incomingRequests.length > 0 && (
              <section className="flex flex-col gap-3">
                <h3 className="font-heading font-bold text-lg text-text">{t('friendRequests')}</h3>
                <div className="grid grid-cols-1 sm:grid-cols-2 gap-4">
                  {incomingRequests.map((request) => {
                    const profile = request.senderProfile
                    const isPending = actionId === request.id

                    return (
                      <div key={request.id} className="flex items-center justify-between gap-3 p-3 rounded-lg bg-surface-2/60 border border-border">
                        <div className="min-w-0">
                          <Link to={`/profile/${request.senderUserId}`} className="block font-semibold text-text text-sm truncate hover:underline no-underline">{getProfileName(profile, request.senderUserId)}</Link>
                        </div>
                        <div className="flex gap-2 shrink-0">
                          <button
                            type="button"
                            onClick={() => void runRelationshipAction(request.id, () => friendsApi.acceptRequest(request.id))}
                            disabled={isPending}
                            className="px-3 py-1.5 bg-primary hover:bg-primary-dark disabled:opacity-60 text-white rounded-lg text-xs font-semibold border-none cursor-pointer transition-colors"
                          >
                            {t('accept')}
                          </button>
                          <button
                            type="button"
                            onClick={() => void runRelationshipAction(request.id, () => friendsApi.declineRequest(request.id))}
                            disabled={isPending}
                            className="px-3 py-1.5 bg-surface-2 hover:bg-surface-hover disabled:opacity-60 text-text rounded-lg text-xs font-semibold border border-border cursor-pointer transition-colors"
                          >
                            {t('decline')}
                          </button>
                        </div>
                      </div>
                    )
                  })}
                </div>
              </section>
            )}

            {outgoingRequests.length > 0 && (
              <section className="flex flex-col gap-3">
                <h3 className="font-heading font-bold text-lg text-text">{t('sentRequests')}</h3>
                <div className="grid grid-cols-1 sm:grid-cols-2 gap-4">
                  {outgoingRequests.map((request) => {
                    const profile = request.receiverProfile
                    const isPending = actionId === request.id

                    return (
                      <div key={request.id} className="flex items-center justify-between gap-3 p-3 rounded-lg bg-surface-2/60 border border-border">
                        <div className="min-w-0">
                          <Link to={`/profile/${request.receiverUserId}`} className="block font-semibold text-text text-sm truncate hover:underline no-underline">{getProfileName(profile, request.receiverUserId)}</Link>
                        </div>
                        <button
                          type="button"
                          onClick={() => void runRelationshipAction(request.id, () => friendsApi.cancelRequest(request.id))}
                          disabled={isPending}
                          className="px-3 py-1.5 bg-surface-2 hover:bg-surface-hover disabled:opacity-60 text-text rounded-lg text-xs font-semibold border border-border cursor-pointer transition-colors shrink-0"
                        >
                          {t('cancel')}
                        </button>
                      </div>
                    )
                  })}
                </div>
              </section>
            )}

            {blockedUsers.length > 0 && (
              <section className="flex flex-col gap-3">
                <h3 className="font-heading font-bold text-lg text-text">{t('blockedUsers')}</h3>
                <div className="grid grid-cols-1 sm:grid-cols-2 gap-3">
                  {blockedUsers.map((blockedUser) => {
                    const profile = blockedProfiles[blockedUser.userId]
                    const isPending = actionId === blockedUser.userId

                    return (
                      <div key={blockedUser.userId} className="flex items-center justify-between gap-3 rounded-lg bg-surface-2/60 border border-border p-3">
                        <div className="min-w-0">
                          <Link to={`/profile/${blockedUser.userId}`} className="block font-semibold text-sm text-text truncate hover:underline no-underline">{getProfileName(profile, blockedUser.userId)}</Link>
                        </div>
                        <button type="button" onClick={() => void runRelationshipAction(blockedUser.userId, () => friendsApi.unblock(blockedUser.userId))} disabled={isPending} className="px-3 py-1.5 rounded-lg bg-surface border border-border text-text text-xs cursor-pointer disabled:opacity-60">{t('unblock')}</button>
                      </div>
                    )
                  })}
                </div>
              </section>
            )}

          </section>
        )}

        {/* ── Photos Tab ── */}
        {tab === 'photos' && (
          <div className="bg-surface rounded-xl card-shadow border border-border p-6 flex flex-col gap-5">
            <div className="border-b border-border pb-3">
              <h2 className="font-heading font-bold text-xl text-text">{t('photos')}</h2>
              <p className="text-sm text-text-muted">{t('photosFromPosts')}</p>
              <Link to="/photos" className="mt-2 inline-block text-sm font-semibold text-primary">Albums</Link>
            </div>
            {isPhotosLoading ? <p className="text-sm text-text-muted">{t('loadingPhotos')}</p> : photos.length === 0 ? <p className="text-sm text-text-muted">{t('noPhotosPosted')}</p> : (
              <div className="grid grid-cols-2 gap-3 sm:grid-cols-3 lg:grid-cols-4">
                {photos.map((photo) => <img key={photo.mediaId} src={photo.url} alt="" className="aspect-square w-full rounded-xl object-cover" />)}
              </div>
            )}
          </div>
        )}
      </div>
    </div>
  )
}
