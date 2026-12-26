import { Box, Typography } from '@mui/material'
import { useCountUp } from './motion'
import { colors } from '../theme/theme'

/** Semicircle gauge drawn with two SVG arcs; the value arc uses stroke-dasharray. */
export function Gauge({ percent, label }: { percent: number; label: string }) {
  const clamped = Math.max(0, Math.min(100, percent))
  const shown = useCountUp(clamped)
  const radius = 80
  const length = Math.PI * radius // half circumference
  return (
    <Box sx={{ position: 'relative', width: '100%', maxWidth: 240, mx: 'auto' }}>
      <svg viewBox="0 0 200 110" width="100%" role="img" aria-label={`${label}: ${clamped}%`}>
        <defs>
          <linearGradient id="gauge-gradient" x1="0" x2="1" y1="0" y2="0">
            <stop offset="0%" stopColor={colors.primary} />
            <stop offset="100%" stopColor={colors.teal} />
          </linearGradient>
        </defs>
        <path d="M 20 100 A 80 80 0 0 1 180 100" fill="none" stroke={colors.track} strokeWidth="16" strokeLinecap="round" />
        <path
          d="M 20 100 A 80 80 0 0 1 180 100"
          fill="none"
          stroke="url(#gauge-gradient)"
          strokeWidth="16"
          strokeLinecap="round"
          style={{ animation: 'rg-draw 700ms ease-out backwards' }}
          strokeDasharray={`${(clamped / 100) * length} ${length}`}
        />
      </svg>
      <Box sx={{ position: 'absolute', inset: 0, display: 'flex', flexDirection: 'column', alignItems: 'center', justifyContent: 'flex-end', pb: 0.5 }}>
        <Typography variant="h4" component="p" sx={{ fontWeight: 750, lineHeight: 1 }}>
          {shown}%
        </Typography>
      </Box>
    </Box>
  )
}
