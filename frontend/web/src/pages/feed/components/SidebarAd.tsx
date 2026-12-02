import { useQuery } from '@tanstack/react-query'
import { useState } from 'react'
import { adsApi, sidebarAdQueryKey } from '../../../api/ads'
import { usePreferences } from '../../../preferences'

export default function SidebarAd() {
  const { t } = usePreferences()
  const [failedImageUrl, setFailedImageUrl] = useState<string | null>(null)
  const { data: banner } = useQuery({
    queryKey: sidebarAdQueryKey,
    queryFn: ({ signal }) => adsApi.getSidebar({ signal }),
    refetchOnWindowFocus: 'always',
  })

  if (!banner) return null

  return (
    <aside
      aria-label={t('sponsored')}
      className="mb-4 w-full min-w-0 max-w-[680px] self-start justify-self-center xl:sticky xl:top-[calc(var(--app-header-height)+1rem)] xl:col-start-3 xl:row-start-1 xl:mb-0 xl:max-w-[400px] xl:justify-self-start"
    >
      <div className="rounded-xl border border-border bg-surface p-3 shadow-sm">
        <span className="mb-2 inline-flex rounded-full border border-border bg-surface-2 px-2.5 py-1 text-xs font-semibold text-text">
          {t('sponsored')}
        </span>
        <p className="mb-2 text-sm font-semibold text-text [overflow-wrap:anywhere]">
          {t('sponsoredBy').replace('{name}', () => banner.sponsorName)}
        </p>
        <a
          href={banner.targetUrl}
          target="_blank"
          rel="noopener noreferrer sponsored"
          className="flex items-center gap-3 rounded-lg text-text no-underline hover:underline focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-primary xl:flex-col xl:items-start"
        >
          {failedImageUrl !== banner.imageUrl && (
            <img
              src={banner.imageUrl}
              alt=""
              width={300}
              height={250}
              decoding="async"
              onError={() => setFailedImageUrl(banner.imageUrl)}
              className="block aspect-[6/5] h-auto w-[40%] max-w-44 shrink-0 rounded-lg bg-surface-2 object-contain xl:w-full xl:max-w-none"
            />
          )}
          <p className="min-w-0 whitespace-pre-wrap text-sm text-text [overflow-wrap:anywhere]">{banner.altText}</p>
        </a>
      </div>
    </aside>
  )
}
