// Browser-specific tokens come first because many browsers also report Chrome or Safari.
const browsers = [
  ['Edge', /\b(?:Edg(?:A|iOS)?|Edge)\/(\d+)/i],
  ['Opera', /\b(?:OPR|OPiOS|Opera)\/(\d+)/i],
  ['Samsung Internet', /\bSamsungBrowser\/(\d+)/i],
  ['Silk', /\bSilk\/(\d+)/i],
  ['Vivaldi', /\bVivaldi\/(\d+)/i],
  ['Firefox', /\b(?:Firefox|FxiOS)\/(\d+)/i],
  ['Android WebView', /\bwv\b.*\bChrome\/(\d+)/i],
  ['Chrome', /\b(?:Chrome|CriOS)\/(\d+)/i],
  ['Chromium', /\bChromium\/(\d+)/i],
  ['Safari', /\bVersion\/(\d+).*\bSafari\//i],
] as const

const operatingSystems = [
  ['Windows Phone', /\bWindows Phone\b/i],
  ['Android', /\bAndroid\b/i],
  ['iOS', /\b(?:iPhone|iPad|iPod)\b/i],
  ['Windows', /\bWindows\b/i],
  ['ChromeOS', /\bCrOS\b/i],
  ['macOS', /\b(?:Macintosh|Mac OS X)\b/i],
  ['Linux', /\bLinux\b/i],
] as const

function getSessionBrowser(userAgent: string) {
  for (const [name, pattern] of browsers) {
    const version = pattern.exec(userAgent)?.[1]
    if (version) return `${name} ${version}`
  }
  return null
}

function getSessionDeviceType(userAgent: string): 'computerDevice' | 'phoneDevice' | 'tabletDevice' | 'unknownDevice' {
  if (/ipad|tablet|kindle|silk|playbook/i.test(userAgent)
    || (/android/i.test(userAgent) && !/mobile/i.test(userAgent))) return 'tabletDevice'
  if (/iphone|ipod|mobile|windows phone/i.test(userAgent)) return 'phoneDevice'
  if (/windows|macintosh|mac os|linux|x11|cros/i.test(userAgent)) return 'computerDevice'
  return 'unknownDevice'
}

export function getSessionDevice(userAgent: string | null) {
  const agent = userAgent ?? ''
  return {
    type: getSessionDeviceType(agent),
    browser: getSessionBrowser(agent),
    operatingSystem: operatingSystems.find(([, pattern]) => pattern.test(agent))?.[0] ?? null,
  }
}
