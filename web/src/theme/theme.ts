import { alpha, createTheme } from '@mui/material'

/**
 * ResultGen "dark glass" theme. Colours are our own; the layout idea follows the reference the
 * product owner shared. Text colours are chosen for at least 4.5:1 contrast on the dark background.
 */
export const colors = {
  ink: '#0B1020',
  inkRaised: '#121A33',
  surface: 'rgba(255, 255, 255, 0.06)',
  surfaceStrong: 'rgba(255, 255, 255, 0.10)',
  border: 'rgba(255, 255, 255, 0.08)',
  text: '#F5F7FF',
  textMuted: '#AAB3CF',
  primary: '#4F6BFF',
  teal: '#2DD4BF',
  amber: '#F5B544',
  coral: '#FF6B6B',
  violet: '#A78BFA',
  // Opaque surfaces for things that float above glass (dialogs, menus): blur behind them is not needed.
  popover: '#161E3A',
} as const

export const theme = createTheme({
  palette: {
    mode: 'dark',
    primary: { main: colors.primary },
    secondary: { main: colors.teal },
    success: { main: colors.teal },
    warning: { main: colors.amber },
    error: { main: colors.coral },
    background: { default: colors.ink, paper: colors.surface },
    text: { primary: colors.text, secondary: colors.textMuted },
    divider: colors.border,
  },
  shape: { borderRadius: 14 },
  typography: {
    fontFamily: '"Inter Variable", "Inter", system-ui, "Segoe UI", Roboto, sans-serif',
    h4: { fontWeight: 650, letterSpacing: '-0.02em' },
    h5: { fontWeight: 650, letterSpacing: '-0.01em' },
    h6: { fontWeight: 600 },
    button: { fontWeight: 600, textTransform: 'none' },
  },
  components: {
    MuiCssBaseline: {
      styleOverrides: {
        body: {
          minHeight: '100vh',
          backgroundColor: colors.ink,
          // Soft glows instead of an image: cheap to render and keeps text readable.
          backgroundImage: [
            `radial-gradient(900px 600px at 10% -10%, ${alpha(colors.teal, 0.16)}, transparent 60%)`,
            `radial-gradient(900px 700px at 100% 0%, ${alpha(colors.primary, 0.22)}, transparent 60%)`,
            `radial-gradient(800px 600px at 50% 120%, ${alpha(colors.violet, 0.12)}, transparent 60%)`,
            `linear-gradient(180deg, ${colors.ink} 0%, ${colors.inkRaised} 100%)`,
          ].join(', '),
          backgroundAttachment: 'fixed',
          fontVariantNumeric: 'tabular-nums',
        },
        '*:focus-visible': {
          outline: `2px solid ${alpha('#8EA2FF', 0.95)}`,
          outlineOffset: 2,
        },
        '@media (prefers-reduced-motion: reduce)': {
          '*, *::before, *::after': {
            animationDuration: '0.01ms !important',
            transitionDuration: '0.01ms !important',
            scrollBehavior: 'auto !important',
          },
        },
      },
    },
    MuiPaper: {
      styleOverrides: {
        root: {
          backgroundImage: 'none',
          backgroundColor: 'rgba(255, 255, 255, 0.04)',
          border: `1px solid ${colors.border}`,
        },
      },
    },
    MuiDialog: {
      styleOverrides: {
        paper: { backgroundColor: colors.popover, borderRadius: 24 },
      },
    },
    MuiPopover: {
      styleOverrides: { paper: { backgroundColor: colors.popover } },
    },
    MuiMenu: {
      styleOverrides: { paper: { backgroundColor: colors.popover } },
    },
    MuiAutocomplete: {
      styleOverrides: { paper: { backgroundColor: colors.popover } },
    },
    MuiDrawer: {
      styleOverrides: {
        paper: { backgroundColor: colors.inkRaised, border: 'none' },
      },
    },
    MuiButton: {
      defaultProps: { disableElevation: true },
      styleOverrides: {
        root: { borderRadius: 999, paddingInline: 18 },
        outlined: { borderColor: colors.border, '&:hover': { borderColor: alpha(colors.text, 0.3) } },
      },
    },
    MuiChip: {
      styleOverrides: { root: { borderRadius: 999, fontWeight: 600 } },
    },
    MuiOutlinedInput: {
      styleOverrides: {
        root: {
          backgroundColor: 'rgba(255, 255, 255, 0.04)',
          borderRadius: 12,
          '& .MuiOutlinedInput-notchedOutline': { borderColor: colors.border },
        },
      },
    },
    MuiListItemButton: {
      styleOverrides: {
        root: {
          borderRadius: 12,
          marginInline: 8,
          marginBlock: 2,
          '&.active, &.Mui-selected': { backgroundColor: colors.surfaceStrong, color: colors.text },
          '&.active .MuiListItemIcon-root': { color: colors.text },
        },
      },
    },
    MuiListItemIcon: {
      styleOverrides: { root: { minWidth: 40, color: colors.textMuted } },
    },
    MuiTableContainer: {
      styleOverrides: { root: { backgroundColor: 'transparent', borderRadius: 16 } },
    },
    MuiTableCell: {
      styleOverrides: {
        root: { borderColor: 'rgba(255, 255, 255, 0.06)' },
        head: { color: colors.textMuted, fontWeight: 600 },
      },
    },
    MuiTableRow: {
      styleOverrides: {
        root: { '&:hover': { backgroundColor: 'rgba(255, 255, 255, 0.03)' } },
      },
    },
    MuiLinearProgress: {
      styleOverrides: {
        root: { height: 8, borderRadius: 999, backgroundColor: 'rgba(255, 255, 255, 0.08)' },
        bar: { borderRadius: 999 },
      },
    },
    MuiAlert: {
      styleOverrides: { root: { borderRadius: 14 } },
    },
  },
})
