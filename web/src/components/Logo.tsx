import { useId } from 'react'
import { Box, Typography } from '@mui/material'
import { colors, headingFont } from '../theme/theme'

/** Graduation cap with a small star. The same drawing is in public/favicon.svg. */
export function LogoMark({ size = 32 }: { size?: number }) {
  const id = useId() // a shared id would point to the copy in the hidden menu on phones
  return (
    <svg width={size} height={size} viewBox="0 0 64 64" aria-hidden style={{ flexShrink: 0 }}>
      <defs>
        <linearGradient id={id} x1="0" y1="0" x2="1" y2="1"><stop stopColor="#A48BFF" /><stop offset="1" stopColor="#6340F5" /></linearGradient>
      </defs>
      <path fill={`url(#${id})`} d="M29 16 3 28.5 29 41l26-12.5zM13 37v9c0 5 7.5 9 16 9s16-4 16-9v-9l-16 7.700zM51 33.500l-3 1.500v13a2 2 0 0 0 4 0V33z" />
      <path fill="#C9BCFF" d="M53 2c1.200 6 3 7.800 9 9-6 1.200-7.800 3-9 9-1.200-6-3-7.800-9-9 6-1.200 7.800-3 9-9z" />
    </svg>
  )
}

/** The mark with the name. `size` is the text size in pixels. */
export function Logo({ size = 20, component = 'p' }: { size?: number | { xs: number; sm: number }; component?: 'p' | 'h1' }) {
  const px = typeof size === 'number' ? size : size.sm
  return (
    <Box sx={{ display: 'flex', alignItems: 'center', gap: px > 30 ? 1.5 : 1 }}>
      <LogoMark size={Math.round(px * 1.35)} />
      <Typography component={component} noWrap sx={{ fontFamily: headingFont, fontSize: size, fontWeight: 800, letterSpacing: '-0.03em', lineHeight: 1.15, color: '#fff' }}>
        ResultGen <Box component="span" sx={{ color: colors.violet }}>AI</Box>
      </Typography>
    </Box>
  )
}
