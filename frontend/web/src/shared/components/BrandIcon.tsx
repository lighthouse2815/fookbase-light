import type { ReactElement } from 'react'
import { attachBrandIconHover } from '../../../../shared/brandIconHover.mts'

export default function BrandIcon({ className = 'h-12 w-12' }: { className?: string }): ReactElement {
  return (
    <span
      ref={attachBrandIconHover}
      aria-hidden="true"
      className={`relative inline-flex shrink-0 items-center justify-center before:absolute before:inset-[3px] before:rounded-full before:bg-[#fe0000] ${className}`}
    >
      <img src="/brand/mew/logo-head.svg" alt="" draggable={false} className="relative z-[1] h-auto w-full object-contain" />
    </span>
  )
}
