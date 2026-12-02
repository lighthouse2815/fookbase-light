import { useLayoutEffect, useRef, useState, type CSSProperties } from 'react'
import './loginCatEarRibbon.css'

const earsPerGroup = 8
const pixelsPerSecond = 36

export default function LoginCatEarRibbon() {
  const ribbonRef = useRef<HTMLDivElement>(null)
  const groupRef = useRef<HTMLDivElement>(null)
  const [layout, setLayout] = useState({ groupWidth: 0, groupCount: 2 })
  const [isVisible, setIsVisible] = useState(false)

  useLayoutEffect(() => {
    const ribbon = ribbonRef.current
    const group = groupRef.current
    if (!ribbon || !group) return

    const measure = () => {
      const groupWidth = group.getBoundingClientRect().width
      if (!groupWidth) return

      const groupCount = Math.ceil(ribbon.getBoundingClientRect().width / groupWidth) + 1
      setLayout(current => current.groupWidth === groupWidth && current.groupCount === groupCount
        ? current
        : { groupWidth, groupCount })
    }
    measure()

    const resize = new ResizeObserver(measure)
    resize.observe(ribbon)
    resize.observe(group)

    const visibility = new IntersectionObserver(([entry]) => setIsVisible(entry.isIntersecting))
    visibility.observe(ribbon)

    return () => {
      resize.disconnect()
      visibility.disconnect()
    }
  }, [])

  return (
    <div ref={ribbonRef} className="login-cat-ear-ribbon" aria-hidden="true">
      <div
        className="login-cat-ear-ribbon__track"
        style={{
          '--login-cat-ear-group-width': `${layout.groupWidth}px`,
          animationDuration: `${layout.groupWidth / pixelsPerSecond}s`,
          animationPlayState: isVisible && layout.groupWidth > 0 ? 'running' : 'paused',
        } as CSSProperties}
      >
        {Array.from({ length: layout.groupCount }, (_, group) => (
          <div key={group} ref={group === 0 ? groupRef : undefined} className="login-cat-ear-ribbon__group">
            {Array.from({ length: earsPerGroup }, (_, index) => (
              <span key={index} className="login-cat-ear-ribbon__item">
                <span className="login-cat-ear-ribbon__ears" />
              </span>
            ))}
          </div>
        ))}
      </div>
    </div>
  )
}
