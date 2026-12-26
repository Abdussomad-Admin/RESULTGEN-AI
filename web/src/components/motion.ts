import { useEffect, useState } from 'react'
import type { SxProps } from '@mui/material'

/** Short, one-time movement when something first appears. Everything here is off when the person asked for reduced motion. */
export const reducedMotion = () => window.matchMedia('(prefers-reduced-motion: reduce)').matches

/** Fades and slides a card in. `order` makes cards follow one another. A CSS animation runs once when the element is created, so
 * loading new data never repeats it. */
export const rise = (order = 0) => ({ animation: 'rg-rise 300ms ease-out backwards', animationDelay: `${Math.min(order, 8) * 50}ms` })

/** The direct children follow one another in. With `skipTables`, parts that hold a table or score grid stay still. */
export function risingChildren({ from = 0, skipTables = false } = {}): SxProps {
  const child = skipTables ? '& > *:not(:has(table, .MuiDataGrid-root))' : '& > *'
  const delays = Object.fromEntries([1, 2, 3, 4, 5, 6].map((n) => [`& > *:nth-of-type(${n})`, { animationDelay: rise(from + n - 1).animationDelay }]))
  return { [child]: rise(from), ...delays }
}

/** True while a chart may draw itself for the first time. Later data changes appear at once. */
export function useChartIntro(ready = true) {
  const [on, setOn] = useState(() => !reducedMotion())
  useEffect(() => {
    if (!ready || !on) return
    const timer = setTimeout(() => setOn(false), 900)
    return () => clearTimeout(timer)
  }, [ready, on])
  return on
}

/** Counts up from 0 once, in about 0.6 seconds. */
export function useCountUp(value: number) {
  const [share, setShare] = useState(() => (reducedMotion() ? 1 : 0))
  useEffect(() => {
    if (reducedMotion()) return
    let frame = 0
    const start = performance.now()
    const step = (now: number) => {
      const t = Math.min(1, (now - start) / 600)
      setShare(1 - (1 - t) ** 3)
      if (t < 1) frame = requestAnimationFrame(step)
    }
    frame = requestAnimationFrame(step)
    // Browsers pause frames in a hidden tab; the real number must still appear.
    const fallback = setTimeout(() => setShare(1), 1000)
    return () => { cancelAnimationFrame(frame); clearTimeout(fallback) }
  }, [])
  return Math.round(value * share)
}
