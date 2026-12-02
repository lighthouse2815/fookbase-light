import { useEffect, useRef, useState, type ReactNode } from 'react'
import type { Rive } from '@rive-app/canvas-lite'
import wasmUrl from '@rive-app/canvas-lite/rive.wasm?url'
import fallbackWasmUrl from '@rive-app/canvas-lite/rive_fallback.wasm?url'
import './loginFightArtwork.css'

const fightName = 'fight'
const coverAttribute = 'data-cat-claw-cover'

export default function LoginFightArtwork({ fallback }: { fallback: ReactNode }) {
  const canvasRef = useRef<HTMLCanvasElement>(null)
  const [status, setStatus] = useState<'loading' | 'ready' | 'unavailable'>('loading')

  useEffect(() => {
    const canvas = canvasRef.current
    if (!canvas || window.matchMedia('(prefers-reduced-motion: reduce)').matches) {
      setStatus('unavailable')
      return
    }

    let active = true
    let animation: Rive | undefined
    let resizeObserver: ResizeObserver | undefined
    let coverObserver: MutationObserver | undefined
    const pointerListeners = new AbortController()

    const cleanup = () => {
      if (!active) return

      active = false
      pointerListeners.abort()
      coverObserver?.disconnect()
      resizeObserver?.disconnect()
      animation?.cleanup()
    }

    const handleFailure = () => {
      if (!active) return

      cleanup()
      setStatus('unavailable')
    }

    void import('@rive-app/canvas-lite').then(({ Rive, RuntimeLoader, Layout, Fit, Alignment, StateMachineInputType }) => {
      if (!active) return

      RuntimeLoader.setWasmUrl(wasmUrl)
      RuntimeLoader.setWasmFallbackUrl(fallbackWasmUrl)
      Rive.suppressDeprecationWarnings = ['state-machine-inputs']
      animation = new Rive({
        src: `${import.meta.env.BASE_URL}riv/fight.riv`,
        canvas,
        artboard: fightName,
        stateMachine: fightName,
        autoplay: false,
        layout: new Layout({ fit: Fit.Cover, alignment: Alignment.BottomCenter }),
        enableRiveAssetCDN: false,
        shouldDisableRiveListeners: true,
        onLoadError: handleFailure,
        onLoad: () => {
          const fight = animation
          if (!active || !fight) return

          const inputs = fight.stateMachineInputs(fightName)
          const start = inputs?.find(input =>
            input.name === 'start-fight' && input.type === StateMachineInputType.Trigger)
          if (!start) {
            handleFailure()
            return
          }

          const resize = () => fight.resizeDrawingSurfaceToCanvas(Math.min(2, window.devicePixelRatio))
          resize()
          resizeObserver = new ResizeObserver(resize)
          resizeObserver.observe(canvas)

          const root = document.documentElement
          const play = () => {
            if (!active || root.hasAttribute(coverAttribute)) return

            coverObserver?.disconnect()
            fight.play(fightName)
            start.fire()

            const eyes = inputs?.find(input =>
              input.name === 'eyesX' && input.type === StateMachineInputType.Number)
            if (eyes) {
              const neutralGaze = eyes.value
              const { signal } = pointerListeners
              window.addEventListener('pointermove', (event) => {
                if (event.pointerType !== 'mouse') return

                // MEW maps horizontal pointer position to the rig's 0–100 range.
                eyes.value = Math.min(100, Math.max(0, (event.clientX / window.innerWidth) * 100))
              }, { passive: true, signal })
              const resetGaze = () => { eyes.value = neutralGaze }
              root.addEventListener('pointerleave', resetGaze, { signal })
              window.addEventListener('blur', resetGaze, { signal })
            }

            setStatus('ready')
          }

          // Let the existing page transition reveal the panel before the fight starts.
          if (root.hasAttribute(coverAttribute)) {
            coverObserver = new MutationObserver(play)
            coverObserver.observe(root, { attributeFilter: [coverAttribute] })
          } else {
            play()
          }
        },
      })
    }).catch(handleFailure)

    return cleanup
  }, [])

  return (
    <section
      aria-hidden="true"
      data-scene={status}
      className="login-fight-artwork"
    >
      <div className="login-fight-artwork__wordmark">
        <span>Fook</span>
        <span>base</span>
      </div>
      {status !== 'ready' && (
        <div className="login-fight-artwork__fallback">{fallback}</div>
      )}
      <div className="login-fight-artwork__viewport">
        <canvas
          ref={canvasRef}
          className={`login-fight-artwork__canvas ${status === 'ready' ? '' : 'invisible'}`}
        />
      </div>
    </section>
  )
}
