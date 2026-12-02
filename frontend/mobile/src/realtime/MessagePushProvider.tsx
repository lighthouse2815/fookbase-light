import { useEffect, type PropsWithChildren } from 'react'
import { AppState, Platform } from 'react-native'
import Constants from 'expo-constants'
import * as Notifications from 'expo-notifications'
import * as SecureStore from 'expo-secure-store'
import { router, useRootNavigationState } from 'expo-router'
import { notificationsApi } from '../api/notifications'
import { useAuth } from '../auth/AuthProvider'

let release: (() => Promise<void>) | undefined

export async function releaseMessagePush() {
  await release?.()
}

function usePushResponse() {
  const navigationKey = useRootNavigationState()?.key
  useEffect(() => {
    if (!navigationKey || (Platform.OS !== 'android' && Platform.OS !== 'ios')) return
    const open = (response: Notifications.NotificationResponse) => {
      const id = response.notification.request.content.data?.conversationId
      if (typeof id !== 'string' || !/^[a-f\d]{8}(?:-[a-f\d]{4}){3}-[a-f\d]{12}$/i.test(id)) return
      Notifications.clearLastNotificationResponse()
      router.push(`/conversations/${id}`)
    }
    const listener = Notifications.addNotificationResponseReceivedListener(open)
    const last = Notifications.getLastNotificationResponse()
    if (last) open(last)
    return () => listener.remove()
  }, [navigationKey])
}

export function MessagePushProvider({ children }: PropsWithChildren) {
  const { session } = useAuth()
  const userId = session?.user.id
  usePushResponse()
  useEffect(() => {
    const projectId = Constants.easConfig?.projectId ?? Constants.expoConfig?.extra?.eas?.projectId
    if (!userId || typeof projectId !== 'string' || !projectId || (Platform.OS !== 'android' && Platform.OS !== 'ios')) return

    const storageKey = `fookbase.message-push.${userId}`
    let active = true
    let registeredToken: string | undefined
    let syncing: Promise<void> | undefined
    let registration: Promise<void> | undefined
    let tokenVersion = 0
    let syncedVersion = -1

    Notifications.setNotificationHandler({
      handleNotification: async () => ({
        shouldShowBanner: true, shouldShowList: true, shouldPlaySound: true, shouldSetBadge: false,
      }),
    })

    const register = () => {
      if (!active || syncing || syncedVersion === tokenVersion) return
      const version = tokenVersion
      syncing = (async () => {
        if (Platform.OS === 'android') {
          await Notifications.setNotificationChannelAsync('default', {
            name: 'Tin nhắn Fookbase', importance: Notifications.AndroidImportance.HIGH,
          })
        }
        const existing = await Notifications.getPermissionsAsync()
        const permission = existing.granted || !existing.canAskAgain ? existing : await Notifications.requestPermissionsAsync()
        if (!permission.granted || !active) return

        const token = (await Notifications.getExpoPushTokenAsync({ projectId })).data
        if (!active) return
        const previousToken = registeredToken ?? await SecureStore.getItemAsync(storageKey)
        if (!active) return
        registration = notificationsApi.registerMessagePush(token, AbortSignal.timeout(2500)).then(async () => {
          registeredToken = token
          await SecureStore.setItemAsync(storageKey, token)
        })
        await registration
        if (!active) return
        if (previousToken && previousToken !== token) {
          await notificationsApi.unregisterMessagePush(previousToken, AbortSignal.timeout(2500))
        }
        syncedVersion = version
      })().catch(() => {}).finally(() => {
        registration = undefined
        syncing = undefined
        if (version !== tokenVersion) register()
      })
    }

    const unregister = async () => {
      active = false
      // Read the stored token too, in case logout happens before this launch finishes registration.
      try {
        await registration?.catch(() => {})
        const token = registeredToken ?? await SecureStore.getItemAsync(storageKey)
        if (token) {
          await notificationsApi.unregisterMessagePush(token, AbortSignal.timeout(2500))
          await SecureStore.deleteItemAsync(storageKey)
        }
      } catch { /* Offline logout still clears the local session. */ }
    }
    release = unregister
    register()

    const tokenListener = Notifications.addPushTokenListener(() => {
      tokenVersion++
      register()
    })
    const appListener = AppState.addEventListener('change', value => {
      if (value === 'active') register()
    })
    return () => {
      active = false
      if (release === unregister) release = undefined
      tokenListener.remove()
      appListener.remove()
      Notifications.setNotificationHandler(null)
    }
  }, [userId])
  return children
}
