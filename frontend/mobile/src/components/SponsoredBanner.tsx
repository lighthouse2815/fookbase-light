import { useState } from 'react'
import { Linking } from 'react-native'
import { Image } from 'expo-image'
import { useQuery } from '@tanstack/react-query'
import { adsApi } from '../api/ads'
import { Button, Card, ErrorNotice, Label } from './ui'

export function SponsoredBanner({ userId }: { userId: string }) {
  const { data: banner } = useQuery({
    queryKey: ['ads-banner', userId],
    queryFn: ({ signal }) => adsApi.banner(signal),
    enabled: !!userId,
    staleTime: 60_000,
  })
  const [failedImage, setFailedImage] = useState('')
  const [linkError, setLinkError] = useState<unknown>(null)
  if (!banner) return null

  return <Card style={{ marginHorizontal: 16 }}>
    <Label muted>Được tài trợ bởi {banner.sponsorName}</Label>
    {failedImage !== banner.imageUrl && <Image
      source={banner.imageUrl}
      style={{ width: '100%', height: 170 }}
      contentFit="contain"
      onError={() => setFailedImage(banner.imageUrl)}
    />}
    <Label>{banner.altText}</Label>
    <Button title="Mở trang nhà tài trợ" secondary compact onPress={() => {
      setLinkError(null)
      if (/^https:\/\//i.test(banner.targetUrl)) void Linking.openURL(banner.targetUrl).catch(setLinkError)
    }} />
    {!!linkError && <ErrorNotice error={linkError} />}
  </Card>
}
