import { lazy, Suspense, useEffect, useRef, useState } from 'react'
import { Bell, BellRing, CalendarDays, ChevronRight, ClipboardList, Flag, LayoutDashboard, LoaderCircle, LogOut, Megaphone, PanelsTopLeft, RefreshCw, ShieldCheck, Users, UsersRound, X } from 'lucide-react'
import { attachBrandIconHover } from '../../shared/brandIconHover.mts'
import { adminApi } from './api/admin'
import type { AuthenticationResponse } from './api/auth'
import type { AdminDashboard as DashboardData, AdminUser, ModerationReport, ReportStatus, ReportTargetType, UserModerationState } from './api/admin'
import { ApiError } from './api/client'
import { PreferenceControls, usePreferences } from './preferences'
import AdProposalsPanel from './AdProposalsPanel'
import CommunityPanel from './CommunityPanel'
import ReportReview from './ReportReview'
import { ImageAvatar } from './ImageAvatar'
import UserDetailDialog from './UserDetailDialog'
import UserModerationDialog, { type UserModerationAction } from './UserModerationDialog'
import SecurityPanel from './SecurityPanel'
import AdminAuditLog from './features/admin-audit/AdminAuditLog'
import AnnouncementsPanel from './features/announcements/AnnouncementsPanel'

const DashboardOverview = lazy(() => import('./DashboardOverview'))

type Tab = 'overview' | 'reports' | 'users' | 'pages' | 'groups' | 'ads' | 'announcements' | 'security' | 'auditLog'
type ReportFilters = { status: ReportStatus | 'all'; target: ReportTargetType | 'all' }
type ReportRequest = ReportFilters & { page?: number | string }
type ReportList = { items: ModerationReport[]; total?: number; nextPage?: number | string }

const defaultReportFilters: ReportFilters = { status: 'pending', target: 'all' }
const reportStatuses = ['pending', 'all', 'reviewed', 'resolved', 'dismissed'] as const
const reportTargets = ['all', 'post', 'user', 'page', 'group'] as const

const shortId = (value: string) => `${value.slice(0, 8)}…${value.slice(-4)}`

export default function AdminDashboard({ username, onSignOut, onSessionChanged, onSessionEnded }: {
  username: string
  onSignOut: () => Promise<void>
  onSessionChanged: (session: AuthenticationResponse) => void
  onSessionEnded: () => void
}) {
  const { language, t } = usePreferences()
  const locale = language === 'vi' ? 'vi-VN' : 'en-US'
  const formatDate = (value: string) => new Intl.DateTimeFormat(locale, { dateStyle: 'medium', timeStyle: 'short' }).format(new Date(value))
  const [currentTime, setCurrentTime] = useState(() => Date.now())
  const [tab, setTab] = useState<Tab>('overview')
  const [dashboard, setDashboard] = useState<DashboardData | null>(null)
  const [reportList, setReportList] = useState<ReportList>({ items: [] })
  const [reportRequest, setReportRequest] = useState<ReportRequest>(defaultReportFilters)
  const [expandedReportId, setExpandedReportId] = useState<string | null>(null)
  const [users, setUsers] = useState<AdminUser[]>([])
  const [detailUserId, setDetailUserId] = useState<string | null>(null)
  const [userAction, setUserAction] = useState<{ user: AdminUser; action: UserModerationAction } | null>(null)
  const [userActionError, setUserActionError] = useState<string | null>(null)
  const [userQuery, setUserQuery] = useState('')
  const [userTotal, setUserTotal] = useState(0)
  const [userOffset, setUserOffset] = useState(0)
  const [loading, setLoading] = useState(true)
  const [isLoadingReports, setIsLoadingReports] = useState(true)
  const [isLoadingUsers, setIsLoadingUsers] = useState(false)
  const [actionId, setActionId] = useState<string | null>(null)
  const [error, setError] = useState<string | null>(null)
  const [reportsPageError, setReportsPageError] = useState<string | true | null>(null)
  const [usersPageError, setUsersPageError] = useState<string | null>(null)
  const [newReportsCount, setNewReportsCount] = useState(0)
  const [userStates, setUserStates] = useState<Record<string, UserModerationState>>({})
  const knownPendingReportIds = useRef<Set<string> | null>(null)

  const loadDashboard = async () => setDashboard(await adminApi.getDashboard())

  const loadUsers = async (offset = 0, append = false, query = userQuery) => {
    const page = await adminApi.getUsers(query, offset)
    setUsers((current) => append ? [...current, ...page.items] : page.items)
    setUserTotal(page.total)
    setUserOffset(page.offset + page.items.length)
  }

  const refresh = async () => {
    setCurrentTime(Date.now())
    setLoading(true)
    setIsLoadingUsers(true)
    setError(null)
    requestReports({ status: reportRequest.status, target: reportRequest.target })
    try {
      await Promise.all([loadDashboard(), loadUsers()])
    } catch (requestError) {
      setError(requestError instanceof ApiError ? requestError.message : t('unableLoad'))
    } finally {
      setLoading(false)
      setIsLoadingUsers(false)
    }
  }

  useEffect(() => {
    let isActive = true

    const loadInitialData = async () => {
      try {
        const [nextDashboard, userPage] = await Promise.all([
          adminApi.getDashboard(),
          adminApi.getUsers('', 0),
        ])
        if (!isActive) return

        setDashboard(nextDashboard)
        setUsers(userPage.items)
        setUserTotal(userPage.total)
        setUserOffset(userPage.offset + userPage.items.length)
      } catch (requestError) {
        if (isActive) setError(requestError instanceof ApiError ? requestError.message : 'Unable to load admin data.')
      } finally {
        if (isActive) setLoading(false)
      }
    }

    void loadInitialData()
    return () => { isActive = false }
  }, [])

  useEffect(() => {
    const { status, target, page } = reportRequest
    const controller = new AbortController()
    const { signal } = controller
    const reportStatus = status === 'all' ? undefined : status

    const fetchPage = async (): Promise<ReportList> => {
      if (target !== 'all') {
        const result = await adminApi.getReportQueue(target, reportStatus, typeof page === 'string' ? page : undefined, signal)
        return { items: result.items, nextPage: result.nextCursor ?? undefined }
      }

      const result = await adminApi.getReports(reportStatus, typeof page === 'number' ? page : 0, undefined, signal)
      const nextOffset = result.offset + result.items.length
      return { items: result.items, total: result.total, nextPage: result.items.length > 0 && nextOffset < result.total ? nextOffset : undefined }
    }

    void fetchPage().then((result) => {
      if (signal.aborted) return
      setReportList((current) => page === undefined ? result : { ...result, items: [...current.items, ...result.items] })
    }).catch((requestError: unknown) => {
      if (!signal.aborted) setReportsPageError(requestError instanceof ApiError ? requestError.message : true)
    }).finally(() => {
      if (!signal.aborted) setIsLoadingReports(false)
    })
    return () => controller.abort()
  }, [reportRequest])

  useEffect(() => {
    let isActive = true

    const checkForNewReports = async () => {
      try {
        const page = await adminApi.getReports('pending', 0, 100)
        if (!isActive) return

        const currentIds = new Set(page.items.map((report) => report.id))
        if (knownPendingReportIds.current) {
          const count = page.items.filter((report) => !knownPendingReportIds.current!.has(report.id)).length
          if (count > 0) setNewReportsCount((current) => current + count)
        }
        knownPendingReportIds.current = currentIds
        setDashboard((current) => current ? { ...current, pendingReports: page.total, reportStatuses: current.reportStatuses?.map(item => item.status === 'pending' ? { ...item, count: page.total } : item) } : current)
      } catch {
        // The regular data request continues to surface connection errors to the administrator.
      }
    }

    void checkForNewReports()
    const intervalId = window.setInterval(() => {
      if (document.visibilityState === 'visible') void checkForNewReports()
    }, 30_000)

    return () => {
      isActive = false
      window.clearInterval(intervalId)
    }
  }, [])

  const requestReports = (request: ReportRequest) => {
    setIsLoadingReports(true)
    setReportsPageError(null)
    setReportRequest({ ...request })
  }

  const changeReportFilters = (filters: ReportFilters) => {
    setExpandedReportId(null)
    setReportList({ items: [] })
    requestReports(filters)
  }

  const searchUsers = async (append = false) => {
    setIsLoadingUsers(true)
    setUsersPageError(null)
    try {
      await loadUsers(append ? userOffset : 0, append)
    } catch (requestError) {
      setUsersPageError(requestError instanceof ApiError ? requestError.message : t('unableSearch'))
    } finally {
      setIsLoadingUsers(false)
    }
  }

  const showPendingReports = () => {
    setNewReportsCount(0)
    setTab('reports')
    changeReportFilters(defaultReportFilters)
  }

  const openUserAction = (user: AdminUser, action: UserModerationAction) => {
    setUserActionError(null)
    setUserAction({ user, action })
  }

  const moderateUser = async (durationHours: number) => {
    if (userAction === null || actionId !== null) return
    const { user, action } = userAction
    setActionId(`moderation-${action}-${user.id}`)
    setUserActionError(null)
    try {
      if (action === 'warn') await adminApi.warnUser(user.id)
      if (action === 'suspend') await adminApi.suspendUser(user.id, durationHours)
      if (action === 'unsuspend') await adminApi.unsuspendUser(user.id)
      if (action === 'disable') await adminApi.disableUser(user.id)
      if (action === 'enable') {
        const state = userStates[user.id]
        const disabledAt = state ? state.disabledAtUtc : user.moderationDisabledAtUtc
        if (!user.isActive && !disabledAt) {
          const updatedUser = await adminApi.updateUserStatus(user.id, true)
          setUsers((current) => current.map((account) => account.id === user.id
            ? { ...account, isActive: updatedUser.isActive }
            : account))
        } else await adminApi.enableUser(user.id)
      }
    } catch (requestError) {
      setUserActionError(requestError instanceof ApiError ? requestError.message : t('unableUpdateAccount'))
      setActionId(null)
      return
    }

    const [state, accounts, overview] = await Promise.allSettled([
      adminApi.getModerationState(user.id),
      loadUsers(),
      loadDashboard(),
    ])
    if (accounts.status === 'fulfilled') {
      setUserStates(({ [user.id]: _previous, ...current }) => current)
    } else if (state.status === 'fulfilled') {
      setUserStates((current) => ({ ...current, [user.id]: state.value }))
    }
    if (accounts.status === 'rejected' || overview.status === 'rejected') setError(t('accountUpdatedRefreshFailed'))
    setUserAction(null)
    setActionId(null)
  }

  const reloadAfterReportAction = () => {
    setIsLoadingReports(true)
    setReportsPageError(null)
    setReportRequest(({ status, target }) => ({ status, target }))
    void loadDashboard()
      .catch((requestError: unknown) => setError(requestError instanceof ApiError ? requestError.message : t('unableReports')))
  }

  const detailUser = users.find((user) => user.id === detailUserId)
  const tabs = [
    { value: 'overview' as const, label: t('overview'), icon: LayoutDashboard },
    { value: 'reports' as const, label: t('reports'), icon: Flag },
    { value: 'users' as const, label: t('users'), icon: Users },
    { value: 'pages' as const, label: t('pages'), icon: PanelsTopLeft },
    { value: 'groups' as const, label: t('groups'), icon: UsersRound },
    { value: 'ads' as const, label: t('ads'), icon: Megaphone },
    { value: 'announcements' as const, label: t('announcements'), icon: BellRing },
    { value: 'security' as const, label: t('security'), icon: ShieldCheck },
    { value: 'auditLog' as const, label: t('auditLog'), icon: ClipboardList },
  ]
  const description = `${tab}Description`
  const PageIcon = (tabs.find((item) => item.value === tab) ?? tabs[0]).icon
  const initial = username.slice(0, 1)
  const communityKind = tab === 'pages' ? 'page' : tab === 'groups' ? 'group' : null

  return (
    <div className="admin-shell">
      <aside className="admin-sidebar">
        <div className="brand"><img ref={attachBrandIconHover} className="brand-mark" draggable={false} src={`${import.meta.env.BASE_URL}logo-head.svg`} alt="" /><div><div className="brand-name">fookbase<span>.</span></div><p className="brand-caption">{t('adminCenter')}</p></div></div>
        <nav className="sidebar-nav" aria-label={t('mainNavigation')}>{tabs.map(({ value, label, icon: Icon }) => <button key={value} type="button" onClick={() => setTab(value)} aria-current={tab === value ? 'page' : undefined}><Icon size={18} /><span>{label}</span>{value === 'reports' && !!dashboard?.pendingReports && <span className="nav-count">{dashboard.pendingReports.toLocaleString(locale)}</span>}</button>)}</nav>
        <div className="sidebar-profile"><span className="avatar">{initial}</span><div className="profile-text"><strong title={username}>{username}</strong><span>{t('administrator')}</span></div><button type="button" onClick={() => void onSignOut()} className="icon-button" aria-label={t('signOut')} title={t('signOut')}><LogOut size={17} /></button></div>
      </aside>
      <div className="admin-main">
        <header className="admin-topbar">
          <div className="breadcrumb"><span>{t('administration')}</span><ChevronRight size={13} /><strong>{t(tab)}</strong></div>
          <div className="brand mobile-brand"><img ref={attachBrandIconHover} className="brand-mark" draggable={false} src={`${import.meta.env.BASE_URL}logo-head.svg`} alt="Fookbase" /><span className="brand-name" aria-hidden="true">fookbase<span>.</span></span></div>
          <div className="topbar-actions"><PreferenceControls /><span className="topbar-divider" /><button type="button" onClick={showPendingReports} title={t('viewPendingReports')} aria-label={`${t('viewPendingReports')}${newReportsCount ? ` · ${newReportsCount} ${t('newReports')}` : ''}`} className="icon-button"><Bell size={18} />{newReportsCount > 0 && <span className="notification-dot">{newReportsCount}</span>}</button><button type="button" onClick={() => void onSignOut()} className="icon-button mobile-signout" aria-label={t('signOut')}><LogOut size={17} /></button></div>
        </header>
        <main className="admin-content" id="main-content">
          <div className="page-heading">
            <div className="page-heading-title">
              <span className="page-heading-icon"><PageIcon size={23} aria-hidden="true" /></span>
              <div><h1>{t(tab)}</h1><p>{t(description)}</p></div>
            </div>
            {(tab === 'overview' || tab === 'reports' || tab === 'users') && <div className="heading-actions">
              <span className="date-chip"><CalendarDays size={14} aria-hidden="true" />{new Intl.DateTimeFormat(locale, { day: 'numeric', month: 'long', year: 'numeric' }).format(new Date())}</span>
              <button type="button" onClick={() => void refresh()} disabled={loading} className="refresh-button"><RefreshCw size={14} className={loading ? 'spin' : ''} />{t('refresh')}</button>
            </div>}
          </div>
          {error && <div role="alert" className="mb-5 flex items-center justify-between gap-4 rounded-xl border border-danger/30 bg-danger/10 p-4 text-sm text-danger"><span>{error}</span><button type="button" aria-label={t('close')} onClick={() => setError(null)}><X size={16} /></button></div>}
          {tab === 'auditLog' ? <AdminAuditLog />
            : tab === 'announcements' ? <AnnouncementsPanel />
            : tab === 'security' ? <SecurityPanel onSessionChanged={onSessionChanged} onSessionEnded={onSessionEnded} />
            : tab === 'ads' ? <AdProposalsPanel /> : communityKind ? <CommunityPanel key={communityKind} kind={communityKind} /> : loading && !dashboard ? <div className="workspace-state" role="status"><LoaderCircle size={28} className="spin" />{t('loadingDashboard')}</div> : !dashboard ? <div className="workspace-state"><ShieldCheck size={30} /><p>{t('unableLoad')}</p><button className="refresh-button" type="button" onClick={() => void refresh()}>{t('retry')}</button></div> : <>
          {tab === 'overview' && <Suspense fallback={<div className="workspace-state" role="status">{t('loadingDashboard')}</div>}><DashboardOverview data={dashboard} onOpenReports={showPendingReports} refreshedAt={currentTime} /></Suspense>}
          {tab === 'reports' && (
            <section className="management-panel overflow-hidden rounded-xl border border-border bg-surface">
              <div className="flex flex-wrap items-center justify-between gap-3 border-b border-border p-4">
                <div>
                  <h2 className="font-heading text-lg font-bold">{t('reportQueue')}</h2>
                  {reportList.total !== undefined && <p className="text-sm text-text-muted">{reportList.total.toLocaleString(locale)} {t('results')}</p>}
                </div>
                <div className="flex flex-wrap gap-2">
                  <select aria-label={t('reportStatus')} value={reportRequest.status}
                    onChange={(event) => changeReportFilters({ status: event.target.value as ReportFilters['status'], target: reportRequest.target })}
                    className="rounded-lg border border-border bg-surface-2 px-3 py-2 text-sm text-text">
                    {reportStatuses.map((status) => <option key={status} value={status}>{t(status === 'all' ? 'allReportStatuses' : status)}</option>)}
                  </select>
                  <select aria-label={t('reportTargetType')} value={reportRequest.target}
                    onChange={(event) => changeReportFilters({ status: reportRequest.status, target: event.target.value as ReportFilters['target'] })}
                    className="rounded-lg border border-border bg-surface-2 px-3 py-2 text-sm text-text">
                    {reportTargets.map((target) => <option key={target} value={target}>{t(target === 'all' ? 'allReportTargets' : target)}</option>)}
                  </select>
                </div>
              </div>
              {reportsPageError && (
                <div role="alert" className="flex items-center justify-between gap-3 border-b border-danger/30 bg-danger/10 px-4 py-3 text-sm text-danger">
                  <span>{reportsPageError === true ? t('unableReports') : reportsPageError}</span>
                  <button type="button" onClick={() => requestReports(reportRequest)} className="font-semibold underline">{t('retry')}</button>
                </div>
              )}
              <div className="divide-y divide-border">
                {isLoadingReports && reportList.items.length === 0 && <p role="status" className="p-8 text-center text-sm text-text-muted">{t('loadingReports')}</p>}
                {!isLoadingReports && !reportsPageError && reportList.items.length === 0 && <p className="p-8 text-center text-sm text-text-muted">{t('noReports')}</p>}
                {reportList.items.map((report) => {
                  const expanded = expandedReportId === report.id
                  const detailId = `report-review-${report.id}`
                  return (
                    <article key={report.id} className="p-4">
                      <div className="flex flex-wrap items-start justify-between gap-3">
                        <div className="min-w-0 flex-1">
                          <div className="flex flex-wrap items-center gap-2">
                            <span className="rounded bg-surface-2 px-2 py-0.5 text-[11px] font-bold uppercase text-text-muted">{t(report.targetType)}</span>
                            <span className="rounded bg-warning/15 px-2 py-0.5 text-[11px] font-bold text-warning">{t(report.status)}</span>
                            <time dateTime={report.createdAtUtc} className="text-xs text-text-light">{formatDate(report.createdAtUtc)}</time>
                          </div>
                          <p className="mt-2 text-sm font-semibold">{t('reason')}: <span className="capitalize">{report.reason}</span></p>
                          {report.details && !expanded && <p className="mt-1 line-clamp-3 whitespace-pre-wrap text-sm text-text-muted [overflow-wrap:anywhere]">{report.details}</p>}
                          <p className="mt-2 text-xs text-text-light">
                            {t('target')}: <span title={report.targetId}>{shortId(report.targetId)}</span>
                            {report.reporterUserId && <> {' · '}{t('reporter')}: <span title={report.reporterUserId}>{shortId(report.reporterUserId)}</span></>}
                          </p>
                        </div>
                        <button type="button" aria-expanded={expanded} aria-controls={expanded ? detailId : undefined} disabled={actionId !== null}
                          onClick={() => setExpandedReportId(expanded ? null : report.id)}
                          className="rounded-lg border border-border px-3 py-1.5 text-xs font-semibold disabled:opacity-60">
                          {t(expanded ? 'hideReportDetails' : 'viewReportDetails')}
                        </button>
                      </div>
                      {expanded && <ReportReview key={report.status} id={detailId} reportId={report.id}
                        working={actionId !== null} onWorkingChange={(working) => setActionId(working ? `report-${report.id}` : null)}
                        onUpdated={reloadAfterReportAction} />}
                    </article>
                  )
                })}
              </div>
              {reportList.nextPage !== undefined && !reportsPageError && (
                <div className="border-t border-border p-4">
                  <button type="button" onClick={() => requestReports({ ...reportRequest, page: reportList.nextPage })} disabled={isLoadingReports}
                    className="w-full rounded-lg border border-border bg-surface-2 py-2 text-sm font-semibold disabled:opacity-60">
                    {t(isLoadingReports ? 'loadingReports' : 'loadMore')}
                  </button>
                </div>
              )}
            </section>
          )}
          {tab === 'users' && <section className="management-panel overflow-hidden rounded-xl border border-border bg-surface"><div className="flex flex-wrap items-center justify-between gap-3 border-b border-border p-4"><div><h2 className="font-heading text-lg font-bold">{t('users')}</h2><p className="text-sm text-text-muted">{userTotal.toLocaleString(locale)} {t('users').toLowerCase()}</p></div><form onSubmit={(event) => { event.preventDefault(); void searchUsers() }} className="flex gap-2"><input aria-label={t('searchAccounts')} value={userQuery} onChange={(event) => setUserQuery(event.target.value)} className="rounded-lg border border-border bg-surface-2 px-3 py-2 text-sm text-text outline-none" placeholder={t('searchAccounts')} /><button disabled={isLoadingUsers} className="rounded-lg bg-primary px-3 py-2 text-sm font-semibold text-white disabled:opacity-60">{isLoadingUsers ? t('loadingAccounts') : t('search')}</button></form></div>{usersPageError && <div className="flex items-center justify-between gap-3 border-b border-danger/30 bg-danger/10 px-4 py-3 text-sm text-danger"><span>{usersPageError}</span><button type="button" onClick={() => void searchUsers()} className="font-semibold underline">{t('retry')}</button></div>}<div className="divide-y divide-border">{isLoadingUsers && users.length === 0 ? <p className="p-8 text-center text-sm text-text-muted">{t('loadingAccounts')}</p> : users.length === 0 ? <p className="p-8 text-center text-sm text-text-muted">{t('noAccounts')}</p> : users.map((user) => { const state = userStates[user.id]; const suspension = state ? state.suspendedUntilUtc : user.suspendedUntilUtc; const suspendedUntil = suspension && new Date(suspension).getTime() > currentTime ? suspension : null; const disabledAt = state ? state.disabledAtUtc : user.moderationDisabledAtUtc; const warnings = state?.warningCount ?? user.warningCount; return <article key={user.id} className="flex flex-wrap items-center justify-between gap-4 p-4">
            <div className="flex min-w-0 items-center gap-3">
              <ImageAvatar name={user.username} avatarUrl={user.avatarUrl} />
              <div className="min-w-0">
                <p className="text-sm font-bold">@{user.username}</p><p className="text-xs text-text-muted">{user.email}</p><div className="mt-1 flex flex-wrap gap-2 text-[11px]"><span className={user.isActive ? 'text-secondary' : 'text-danger'}>{user.isActive ? t('active') : t('disabled')}</span>{disabledAt && <span className="text-danger">{t('moderationDisabled')}</span>}{suspendedUntil && <span className="text-warning">{t('suspendedUntil')} {formatDate(suspendedUntil)}</span>}<span className="text-warning">{warnings} {t('warnings')}</span>{user.roles.map((role) => <span key={role} className="text-primary">{role}</span>)}<span className="text-text-light">{t('joined')} {formatDate(user.createdAt)}</span></div>
              </div>
            </div>
            <div className="flex flex-wrap gap-2">
              <button type="button" aria-haspopup="dialog" onClick={() => setDetailUserId(user.id)}
                className="rounded-lg border border-border bg-surface-2 px-3 py-1.5 text-xs font-semibold">{t('viewUserDetails')}</button>
              {!user.roles.includes('Admin') && <>
                <button type="button" aria-haspopup="dialog" disabled={actionId !== null} onClick={() => openUserAction(user, 'warn')}
                  className="rounded-lg border border-border bg-surface-2 px-3 py-1.5 text-xs font-semibold">{t('warn')}</button>
                <button type="button" aria-haspopup="dialog" disabled={actionId !== null}
                  onClick={() => openUserAction(user, suspendedUntil ? 'unsuspend' : 'suspend')}
                  className={`rounded-lg px-3 py-1.5 text-xs font-semibold ${suspendedUntil ? 'bg-secondary/15 text-secondary' : 'bg-warning/15 text-warning'}`}>
                  {t(suspendedUntil ? 'unsuspend' : 'suspend')}
                </button>
                <button type="button" aria-haspopup="dialog" disabled={actionId !== null}
                  onClick={() => openUserAction(user, disabledAt || !user.isActive ? 'enable' : 'disable')}
                  className={`rounded-lg px-3 py-1.5 text-xs font-semibold ${disabledAt || !user.isActive ? 'bg-secondary/15 text-secondary' : 'bg-danger/15 text-danger'}`}>
                  {t(disabledAt || !user.isActive ? 'enable' : 'disable')}
                </button>
              </>}
            </div>
          </article>})}</div>{userOffset < userTotal && <div className="border-t border-border p-4"><button type="button" onClick={() => void searchUsers(true)} disabled={isLoadingUsers} className="w-full rounded-lg border border-border bg-surface-2 py-2 text-sm font-semibold disabled:opacity-60">{isLoadingUsers ? t('loadingAccounts') : t('loadMore')}</button></div>}</section>}
        </>}
          {tab === 'users' && detailUser && <UserDetailDialog
            key={detailUser.id} user={detailUser} moderationState={userStates[detailUser.id]} currentTime={currentTime}
            onClose={() => setDetailUserId(null)} />}
          {tab === 'users' && userAction && <UserModerationDialog {...userAction}
            saving={actionId !== null} error={userActionError}
            onClose={() => setUserAction(null)} onConfirm={(hours) => void moderateUser(hours)} />}
          <footer className="admin-footer">© {new Date().getFullYear()} Fookbase</footer>
        </main>
      </div>
    </div>
  )
}
