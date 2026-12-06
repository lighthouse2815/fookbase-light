import emojiPaths from './mewEmojis.mts'

const loadedEmojisByLogo = new Map<string, string[]>()

export function attachBrandIconHover(target: HTMLElement | null) {
  if (!target || !window.matchMedia('(hover: hover) and (pointer: fine)').matches) return

  const logo = target instanceof HTMLImageElement ? target : target.querySelector('img')
  if (!logo) return

  const originalSrc = logo.src
  const preload = () => {
    if (loadedEmojisByLogo.has(originalSrc)) return

    const loaded: string[] = []
    loadedEmojisByLogo.set(originalSrc, loaded)
    for (const path of emojiPaths) {
      const image = new Image()
      image.addEventListener('load', () => loaded.push(image.src), { once: true })
      image.src = new URL(path, originalSrc).href
    }
  }

  const showEmoji = () => {
    const loaded = loadedEmojisByLogo.get(originalSrc)
    if (loaded?.length) logo.src = loaded[Math.floor(Math.random() * loaded.length)]
  }
  const restoreLogo = () => { logo.src = originalSrc }

  const hasIdleCallback = 'requestIdleCallback' in window
  const preloadId = hasIdleCallback ? window.requestIdleCallback(preload) : window.setTimeout(preload, 0)
  target.addEventListener('mouseenter', showEmoji)
  target.addEventListener('mouseleave', restoreLogo)

  return () => {
    if (hasIdleCallback) window.cancelIdleCallback(preloadId)
    else window.clearTimeout(preloadId)
    target.removeEventListener('mouseenter', showEmoji)
    target.removeEventListener('mouseleave', restoreLogo)
    restoreLogo()
  }
}
