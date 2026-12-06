import { useEffect, useLayoutEffect, useRef, useState } from 'react'
import type { Rive } from '@rive-app/canvas-lite'
import wasmUrl from '@rive-app/canvas-lite/rive.wasm?url'
import fallbackWasmUrl from '@rive-app/canvas-lite/rive_fallback.wasm?url'
import animationUrl from './page-transition.riv?url'
import { usePreferences } from '../../preferences'

const animationName = 'page-transition'

export default function CatClawTransition() {
  const { catClawEnabled } = usePreferences()
  return catClawEnabled ? <CatClawAnimation /> : null
}

function CatClawAnimation() {
  const canvasRef = useRef<HTMLCanvasElement>(null)
  const [visit, setVisit] = useState(0)
  const [finishedVisit, setFinishedVisit] = useState<number | undefined>(() =>
    document.documentElement.hasAttribute('data-cat-claw-startup-expired') ? 0 : undefined)

  useEffect(() => {
    const replayOnRestore = (event: PageTransitionEvent) => {
      if (event.persisted) setVisit(current => current + 1)
    }

    window.addEventListener('pageshow', replayOnRestore)
    return () => window.removeEventListener('pageshow', replayOnRestore)
  }, [])

  useLayoutEffect(() => {
    const root = document.documentElement
    const canvas = canvasRef.current
    const reveal = () => { delete root.dataset.catClawCover }
    delete root.dataset.catClawStartupExpired
    if (!canvas || window.matchMedia('(prefers-reduced-motion: reduce)').matches) {
      reveal()
      return
    }

    root.dataset.catClawCover = 'playing'
    let active = true
    let animation: Rive | undefined
    let playbackTimer: number | undefined

    const resize = () => animation?.resizeDrawingSurfaceToCanvas(Math.min(1.25, window.devicePixelRatio))

    const cleanup = () => {
      if (!active) return
      active = false
      reveal()
      window.clearTimeout(startupTimer)
      window.clearTimeout(playbackTimer)
      window.removeEventListener('resize', resize)
      animation?.cleanup()
    }

    const finish = () => {
      if (!active) return
      cleanup()
      setFinishedVisit(visit)
    }

    const startupTimer = window.setTimeout(finish, 4000)

    void import('@rive-app/canvas-lite').then(({ Rive, RuntimeLoader, Layout, Fit }) => {
      if (!active) return

      RuntimeLoader.setWasmUrl(wasmUrl)
      RuntimeLoader.setWasmFallbackUrl(fallbackWasmUrl)
      // The original MEW file uses legacy state machine inputs.
      Rive.suppressDeprecationWarnings = ['state-machine-inputs']
      animation = new Rive({
        src: animationUrl,
        canvas,
        artboard: animationName,
        stateMachine: animationName,
        layout: new Layout({ fit: Fit.Cover }),
        autoplay: false,
        enableRiveAssetCDN: false,
        shouldDisableRiveListeners: true,
        onLoadError: finish,
        onLoad: () => {
          if (!active || !animation) return

          const inputs = animation.stateMachineInputs(animationName)
          const fire = inputs?.find(input => input.name === 'fire')
          const loaded = inputs?.find(input => input.name === 'loaded')
          if (!fire || !loaded) {
            finish()
            return
          }

          resize()
          window.addEventListener('resize', resize)
          loaded.value = false
          animation.play()

          // Match MEW's timing for the swipe, reveal, and exit.
          playbackTimer = window.setTimeout(() => {
            inputs?.find(input => input.name === 'color-black')?.fire()
            fire.fire()
            playbackTimer = window.setTimeout(() => {
              loaded.value = true
              window.clearTimeout(startupTimer)
              reveal()
              playbackTimer = window.setTimeout(finish, 1650)
            }, 1000)
          }, 100)
        },
      })
    }).catch(finish)

    return cleanup
  }, [visit])

  if (finishedVisit === visit) return null

  return (
    <canvas
      key={visit}
      ref={canvasRef}
      aria-hidden="true"
      data-cat-claw-canvas
      className="pointer-events-none fixed inset-0 z-[99] h-full w-full motion-reduce:hidden"
    />
  )
}
