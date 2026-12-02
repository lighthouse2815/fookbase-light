import { Component, createRef, type ReactNode } from 'react'
import './loginFormTransition.css'

const reducedMotionQuery = '(prefers-reduced-motion: reduce)'
const assembleDelay = 1380
const assembleDuration = 760
const maxStagger = 120
const revealDuration = assembleDelay + assembleDuration + maxStagger

// Pieces share vertices so the assembled edges line up at any form size.
const vertices = [
  [0, 0], [35, 0], [72, 0], [100, 0],
  [0, 29], [27, 23], [58, 35], [100, 21],
  [0, 64], [35, 59], [70, 65], [100, 53],
  [0, 100], [24, 100], [76, 100], [100, 100],
]
const pieces = [
  [0, 1, 5, 4], [1, 2, 6, 5], [2, 3, 7, 6],
  [4, 5, 9, 8], [5, 6, 9], [6, 10, 9], [6, 7, 11, 10],
  [8, 9, 13, 12], [9, 10, 14, 13], [10, 11, 14], [11, 15, 14],
].map((indices) => {
  const points = indices.map((index) => vertices[index])
  const x = Math.min(...points.map(([left]) => left))
  const y = Math.min(...points.map(([, top]) => top))
  const width = Math.max(...points.map(([right]) => right)) - x
  const height = Math.max(...points.map(([, bottom]) => bottom)) - y
  const corners = points.map(([left, top]) => [(left - x) / width, (top - y) / height])
  const clipPath = `polygon(${corners.map(([left, top]) => `${left * 100}% ${top * 100}%`).join(', ')})`
  return { x, y, width, height, corners, clipPath }
})
const landingOrder = [2, 5, 9, 1, 4, 7, 10, 0, 3, 6, 8]

type Bounds = { left: number; top: number; width: number; height: number }
type FormFrame = { bounds: Bounds; surface: HTMLElement }
type Snapshot = { hadFocus: boolean; outgoing?: FormFrame }
type Props = { mode: string; children: ReactNode }

function captureForm(pane: HTMLElement, layer: HTMLElement): FormFrame {
  const { left, top, width, height } = pane.getBoundingClientRect()
  const layerBounds = layer.getBoundingClientRect()
  const surface = pane.cloneNode(true) as HTMLElement
  // The decorative copies never carry values typed into the auth form.
  surface.querySelectorAll('input').forEach((input) => {
    input.removeAttribute('value')
    input.value = ''
  })
  const originalSelects = pane.querySelectorAll('select')
  surface.querySelectorAll('select').forEach((select, index) => {
    const original = originalSelects[index]
    const option = original.options[original.selectedIndex]
    if (option) select.replaceChildren(new Option(option.text))
  })
  return { bounds: { left: left - layerBounds.left, top: top - layerBounds.top, width, height }, surface }
}

function place(element: HTMLElement, { left, top, width, height }: Bounds) {
  Object.assign(element.style, { left: `${left}px`, top: `${top}px`, width: `${width}px`, height: `${height}px` })
}

function move(x: number, y: number, angle: number, scaleX = 1, scaleY = scaleX) {
  return `translate3d(${x}px, ${y}px, 0) rotate(${angle}deg) scale(${scaleX}, ${scaleY})`
}

function progress(time: number) {
  return time / revealDuration
}

function pieceBounds(bounds: Bounds, piece: typeof pieces[number]): Bounds {
  return {
    left: bounds.left + bounds.width * piece.x / 100,
    top: bounds.top + bounds.height * piece.y / 100,
    width: bounds.width * piece.width / 100,
    height: bounds.height * piece.height / 100,
  }
}

function animatePieces(layer: HTMLElement, outgoing: FormFrame, incoming: FormFrame, floor: number) {
  const width = layer.clientWidth
  const spread = Math.min(width * 0.99, 1340)
  const floorLeft = Math.min(width - spread, Math.max(0, outgoing.bounds.left + outgoing.bounds.width / 2 - spread / 2))
  const floorDepth = Math.min(13, width / 28)
  const burstHeight = Math.min(window.innerHeight * 0.22, 175)

  return pieces.flatMap((piece, index) => {
    const source = pieceBounds(outgoing.bounds, piece)
    const target = pieceBounds(incoming.bounds, piece)
    const holder = document.createElement('div')
    holder.className = 'login-shatter__piece'
    holder.style.clipPath = piece.clipPath
    place(holder, source)

    const front = outgoing.surface.cloneNode(true) as HTMLElement
    place(front, {
      ...outgoing.bounds,
      left: outgoing.bounds.left - source.left,
      top: outgoing.bounds.top - source.top,
    })
    const nextFace = document.createElement('div')
    nextFace.className = 'login-shatter__face'
    const next = incoming.surface.cloneNode(true) as HTMLElement
    place(next, {
      ...incoming.bounds,
      left: incoming.bounds.left - target.left,
      top: incoming.bounds.top - target.top,
    })
    const scaleX = target.width / source.width
    const scaleY = target.height / source.height
    nextFace.style.transform = `scale(${1 / scaleX}, ${1 / scaleY})`
    nextFace.append(next)
    holder.append(front, nextFace)
    layer.append(holder)

    const centerX = source.left + source.width / 2
    const centerY = source.top + source.height / 2
    const slot = landingOrder[index]
    const landX = floorLeft + (slot + 0.5) / pieces.length * spread - centerX
    const angle = (index % 2 ? -1 : 1) * (62 + index * 23 % 102)
    const radians = angle * Math.PI / 180
    // Put the lowest visible corner on the floor, even when the piece is rotated.
    const bottom = Math.max(...piece.corners.map(([x, y]) =>
      (x - 0.5) * source.width * Math.sin(radians) + (y - 0.5) * source.height * Math.cos(radians)))
    const landY = floor + slot % 3 * floorDepth - centerY - bottom
    const landed = move(landX, landY, angle)
    const slide = Math.sign(landX) * Math.min(16, Math.abs(landX) * 0.12)
    const burstX = landX * 0.59 + (piece.x + piece.width / 2 - 48) / 52 * Math.min(width * 0.38, 205)
    const burstY = ((piece.y + piece.height / 2) / 100 - 0.95) * burstHeight
    const landAt = 850 + index * 67 % 154
    const liftAt = assembleDelay + index * 37 % (maxStagger + 1)

    const endX = target.left + target.width / 2 - centerX
    const endY = target.top + target.height / 2 - centerY
    const travelX = endX - landX
    const travelY = endY - landY
    const rising = move(
      landX + travelX * 0.42,
      landY + travelY * 0.43 - 28,
      angle * 0.56,
      1 + (scaleX - 1) * 0.43,
      1 + (scaleY - 1) * 0.43,
    )
    const assembled = move(endX, endY, 0, scaleX, scaleY)

    return [
      holder.animate([
        { transform: 'none', easing: 'ease-in' },
        { transform: move(burstX * 0.018, burstY * 0.025, angle * 0.015), offset: progress(135 + index * 17 % 70), easing: 'cubic-bezier(0.13, 0.72, 0.34, 1)' },
        { transform: move(burstX, burstY, angle * 0.52), offset: progress(425 + index * 13 % 85), easing: 'cubic-bezier(0.38, 0.05, 0.78, 0.55)' },
        { transform: move(landX - slide, landY, angle), offset: progress(landAt), easing: 'ease-out' },
        { transform: move(landX - slide * 0.32, landY - 12 - index % 4 * 5, angle), offset: progress(landAt + 75), easing: 'ease-in' },
        { transform: landed, offset: progress(landAt + 157) },
        { transform: landed, offset: progress(liftAt), easing: 'cubic-bezier(0.4, 0.04, 0.68, 0.65)' },
        { transform: rising, offset: progress(liftAt + 310), easing: 'cubic-bezier(0.23, 0.67, 0.42, 1)' },
        { transform: move(endX + travelX * 0.013, endY + travelY * 0.014, -angle * 0.025, scaleX, scaleY), offset: progress(liftAt + 640), easing: 'ease-out' },
        { transform: assembled, offset: progress(liftAt + assembleDuration) },
        { transform: assembled },
      ], { duration: revealDuration, fill: 'both' }),
      nextFace.animate([{ opacity: 0 }, { opacity: 1 }], { delay: liftAt + 55, duration: 260, fill: 'both' }),
    ]
  })
}

function animateImpact(layer: HTMLElement, bounds: Bounds, floor: number) {
  const originX = bounds.left + bounds.width * 0.48
  const originY = bounds.top + bounds.height * 0.41
  const left = `${originX}px`
  const top = `${originY}px`
  const cracks = document.createElement('div')
  cracks.className = 'login-shatter__cracks'
  place(cracks, bounds)
  const burst = document.createElement('div')
  burst.className = 'login-shatter__burst'
  Object.assign(burst.style, { left, top })
  const ground = document.createElement('div')
  ground.className = 'login-shatter__ground'
  ground.style.top = `${floor}px`
  layer.append(cracks, burst, ground)

  const width = layer.clientWidth
  const chipReach = Math.min(width * 0.58, 640)
  const chips = Array.from({ length: 28 }, (_, index) => {
    const chip = document.createElement('div')
    chip.className = 'login-shatter__chip'
    Object.assign(chip.style, { left, top })
    layer.append(chip)

    const angle = index * 137.5
    const radians = angle * Math.PI / 180
    const distance = chipReach * (0.38 + index * 37 % 100 / 145)
    const x = Math.min(width - originX - 8, Math.max(8 - originX, Math.cos(radians) * distance))
    const y = Math.sin(radians) * distance * 0.64
    const size = 0.58 + index % 7 * 0.18
    const spin = (index % 2 ? -1 : 1) * (115 + index % 5 * 46)
    const groundY = floor - originY + index % 4 * 4
    const resting = move(x, groundY, angle + spin, size)
    const launchAt = 145 + index * 23 % 155
    const landAt = 805 + index * 43 % 235
    const liftAt = assembleDelay + index * 23 % (maxStagger + 1)
    return chip.animate([
      { opacity: 0, transform: move(0, 0, angle, size), offset: progress(launchAt), easing: 'ease-out' },
      { opacity: 1, transform: move(x * 0.7, y * 0.7 - 32, angle + spin * 0.32, size), offset: progress(launchAt + 245), easing: 'ease-in' },
      { opacity: 1, transform: resting, offset: progress(landAt), easing: 'ease-out' },
      { opacity: 1, transform: move(x, groundY - 9 - index % 4 * 3, angle + spin, size), offset: progress(landAt + 54), easing: 'ease-in' },
      { opacity: 1, transform: resting, offset: progress(landAt + 112) },
      { opacity: 1, transform: resting, offset: progress(liftAt), easing: 'ease-in' },
      { opacity: 0, transform: move(x * 0.46, groundY - Math.min(290, window.innerHeight * 0.36), angle + spin * 1.35, size), offset: progress(liftAt + 510) },
      { opacity: 0 },
    ], { duration: revealDuration, fill: 'both' })
  })

  return [
    ...chips,
    cracks.animate([
      { opacity: 1 },
      { opacity: 1, offset: 0.42 },
      { opacity: 0 },
    ], { duration: 340, fill: 'both' }),
    burst.animate([
      { opacity: 0, scale: '.35', easing: 'ease-out' },
      { opacity: 0.9, scale: '.9', offset: 0.25, easing: 'ease-out' },
      { opacity: 0, scale: '1.55' },
    ], { delay: 137, duration: 440, fill: 'both' }),
    ground.animate([
      { opacity: 0 },
      { opacity: 0.85, offset: 0.21 },
      { opacity: 0.85, offset: 0.67 },
      { opacity: 0 },
    ], { delay: 640, duration: 1260, fill: 'both' }),
  ]
}

export default class LoginFormTransition extends Component<Props, object, Snapshot | null> {
  private pane = createRef<HTMLElement>()
  private layer = createRef<HTMLDivElement>()
  private cleanup?: () => void

  private stopAnimation = () => this.cleanup?.()

  getSnapshotBeforeUpdate(previous: Props): Snapshot | null {
    const pane = this.pane.current
    const layer = this.layer.current
    if (previous.mode === this.props.mode || !pane || !layer) return null

    this.stopAnimation()
    const hadFocus = pane.contains(document.activeElement)
    const canAnimate = typeof pane.animate === 'function' && !window.matchMedia(reducedMotionQuery).matches
    return { hadFocus, outgoing: canAnimate ? captureForm(pane, layer) : undefined }
  }

  componentDidUpdate(_previous: Props, _state: object, snapshot: Snapshot | null) {
    const pane = this.pane.current
    const layer = this.layer.current
    if (!snapshot || !pane || !layer) return

    const heading = pane.querySelector('h1')
    if (heading) {
      if (snapshot.hadFocus) heading.focus({ preventScroll: true })
      const { top, bottom } = heading.getBoundingClientRect()
      if (top < 0 || bottom > window.innerHeight) {
        heading.scrollIntoView({ block: 'nearest', behavior: 'instant' })
      }
    }

    const motion = window.matchMedia(reducedMotionQuery)
    if (!snapshot.outgoing || motion.matches) return

    const incoming = captureForm(pane, layer)
    const visibleBottom = Math.min(layer.clientHeight, window.innerHeight - layer.getBoundingClientRect().top)
    const floor = visibleBottom - Math.min(70, window.innerHeight * 0.09)
    const animations = [
      ...animateImpact(layer, snapshot.outgoing.bounds, floor),
      ...animatePieces(layer, snapshot.outgoing, incoming, floor),
    ]
    const reveal = pane.animate([
      { opacity: 0 },
      { opacity: 0, offset: 0.92 },
      { opacity: 1 },
    ], { duration: revealDuration, fill: 'both' })
    animations.push(reveal)
    pane.dataset.shattering = ''

    const finish = () => {
      if (this.cleanup !== finish) return
      this.cleanup = undefined
      delete pane.dataset.shattering
      layer.replaceChildren()
      animations.forEach((animation) => animation.cancel())
      window.removeEventListener('resize', finish)
      motion.removeEventListener('change', finish)
    }
    this.cleanup = finish
    window.addEventListener('resize', finish)
    motion.addEventListener('change', finish)
    void reveal.finished.then(finish, finish)
  }

  componentWillUnmount() {
    this.stopAnimation()
  }

  render() {
    return (
      <>
        <section ref={this.pane} className="login-form-pane" onFocusCapture={this.stopAnimation}>
          {this.props.children}
        </section>
        <div ref={this.layer} className="login-shatter" aria-hidden="true" inert />
      </>
    )
  }
}
