import { useState } from 'react'
import { openBrowserAsync } from 'expo-web-browser'
import { AppHeader, Button, Card, ErrorNotice, Label, Screen } from '../components/ui'

const webBaseUrl = process.env.EXPO_PUBLIC_WEB_BASE_URL ?? 'https://www.fookbase.io.vn'

export default function Games() {
  const [error, setError] = useState<unknown>(null)
  return <Screen>
    <AppHeader title="Trò chơi" />
    <Card>
      <Label>Chơi các trò của Fookbase trong trình duyệt. Bạn có thể cần đăng nhập trên web.</Label>
      <Button title="Mở khu trò chơi" onPress={() => {
        setError(null)
        void (async () => {
          const url = new URL('/games', webBaseUrl)
          if (url.protocol !== 'https:' || url.username || url.password) throw new Error('Khu trò chơi cần địa chỉ web HTTPS.')
          await openBrowserAsync(url.href)
        })().catch(setError)
      }} />
      {!!error && <ErrorNotice error={error} />}
    </Card>
  </Screen>
}
