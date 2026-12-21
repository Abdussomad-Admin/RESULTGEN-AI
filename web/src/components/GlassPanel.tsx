import { Box, type BoxProps } from '@mui/material'
import { colors } from '../theme/theme'

/**
 * A large translucent "glass" surface. Only these big panels use backdrop blur: blur is recalculated
 * whenever content behind it changes, which is costly on integrated graphics, so small elements use a
 * plain translucent fill instead.
 */
export function GlassPanel({ sx, children, ...rest }: BoxProps) {
  return (
    <Box
      {...rest}
      sx={[
        {
          backgroundColor: colors.surface,
          border: `1px solid ${colors.border}`,
          borderRadius: '24px',
          boxShadow: '0 20px 50px rgba(0, 0, 0, 0.35)',
          backdropFilter: 'blur(18px) saturate(140%)',
          WebkitBackdropFilter: 'blur(18px) saturate(140%)',
          p: { xs: 2, md: 3 },
          minWidth: 0,
        },
        ...(Array.isArray(sx) ? sx : [sx]),
      ]}
    >
      {children}
    </Box>
  )
}

/** A smaller card inside a glass panel: translucent fill, no blur. */
export function InsetCard({ sx, children, ...rest }: BoxProps) {
  return (
    <Box
      {...rest}
      sx={[
        {
          backgroundColor: 'rgba(255, 255, 255, 0.04)',
          border: `1px solid ${colors.border}`,
          borderRadius: '20px',
          p: 2.5,
          minWidth: 0,
        },
        ...(Array.isArray(sx) ? sx : [sx]),
      ]}
    >
      {children}
    </Box>
  )
}
