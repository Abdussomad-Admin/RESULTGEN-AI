import { alpha, createTheme, type Theme } from '@mui/material'

/**
 * ResultGen theme: navy glass with violet, after the picture the product owner chose. Text colours keep at least 4.5:1 contrast on
 * the glass. `violet` is the brand colour for fills; `violetText` is the lighter one for links and small text.
 */
export const colors = {
  ink: '#070C2B',
  inkRaised: '#0D1440',
  surface: 'rgba(20, 28, 80, 0.55)',
  inset: 'rgba(28, 38, 100, 0.45)',
  surfaceStrong: 'rgba(124, 92, 255, 0.24)',
  field: 'rgba(15, 22, 70, 0.7)',
  track: 'rgba(199, 203, 234, 0.14)',
  border: 'rgba(255, 255, 255, 0.12)',
  text: '#F7F8FF',
  textMuted: '#C7CBEA',
  primary: '#7656FF', // a touch deeper than the brand violet, so that white text on it keeps 4.5:1
  violet: '#7C5CFF',
  violetText: '#B3A5FF',
  blue: '#74ABFF',
  teal: '#2DD4BF',
  amber: '#F5B544',
  coral: '#FF8C8C',
  // Opaque surfaces for things that float above glass (dialogs, menus): blur behind them is not needed.
  popover: '#111A4D',
} as const

/** Names and headings. Body text is Inter. Both are bundled with the app (SIL Open Font License 1.1). */
export const headingFont = '"Plus Jakarta Sans Variable", "Inter Variable", system-ui, sans-serif'

export const theme = createTheme({
  palette: {
    mode: 'dark',
    primary: { main: colors.primary, light: colors.violetText, dark: '#5B36EE', contrastText: '#FFFFFF' },
    secondary: { main: colors.blue },
    info: { main: colors.blue },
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
    h1: { fontFamily: headingFont }, h2: { fontFamily: headingFont }, h3: { fontFamily: headingFont },
    h4: { fontFamily: headingFont, fontWeight: 750, letterSpacing: '-0.02em' },
    h5: { fontFamily: headingFont, fontWeight: 700, letterSpacing: '-0.01em' },
    h6: { fontFamily: headingFont, fontWeight: 700 },
    button: { fontWeight: 600, textTransform: 'none' },
  },
  components: {
    MuiCssBaseline: {
      styleOverrides: {
        html: { colorScheme: 'dark', scrollbarColor: 'rgba(179, 165, 255, 0.45) transparent', scrollbarWidth: 'thin' },
        body: {
          minHeight: '100vh',
          backgroundColor: colors.ink, // the waves are drawn by components/Backdrop.tsx
          fontVariantNumeric: 'tabular-nums',
        },
        '*:focus-visible': {
          outline: '2px solid #C9BCFF',
          outlineOffset: 2,
        },
        '@keyframes rg-rise': { from: { opacity: 0, transform: 'translateY(12px)' } },
        '@keyframes rg-grow': { from: { transform: 'translateX(-100%)' } },
        '@keyframes rg-draw': { from: { strokeDasharray: '0 999' } },
        '.MuiLinearProgress-determinate .MuiLinearProgress-bar': { animation: 'rg-grow 600ms ease-out backwards' },
        '@media (prefers-reduced-motion: reduce)': {
          '*, *::before, *::after': {
            animationDuration: '0.01ms !important',
            animationDelay: '0s !important',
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
          backgroundColor: colors.inset,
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
      variants: [
        {
          props: { variant: 'contained', color: 'primary' },
          style: {
            // White on both ends is at least 4.5:1, also for small buttons.
            '&:not(.Mui-disabled)': { background: 'linear-gradient(90deg, #7250FF, #6340F5)' },
            '&:not(.Mui-disabled):hover': { background: 'linear-gradient(90deg, #6846F7, #5733E6)', boxShadow: '0 6px 22px rgba(124, 92, 255, 0.45)' },
            '&:not(.Mui-disabled):active': { background: '#5230DD' },
          },
        },
      ],
      styleOverrides: {
        root: { borderRadius: 999, paddingInline: 18 },
        text: { color: colors.violetText },
        outlined: { color: colors.text, borderColor: 'rgba(199, 203, 234, 0.32)', '&:hover': { borderColor: alpha(colors.text, 0.3) } },
      },
    },
    MuiChip: {
      styleOverrides: { root: { borderRadius: 999, fontWeight: 600 } },
      variants: [{ props: { variant: 'outlined', color: 'primary' }, style: { color: colors.violetText, borderColor: colors.violetText } }],
    },
    MuiLink: { styleOverrides: { root: { color: colors.violetText } } },
    // Labels stand above their field, never inside its border.
    MuiInputLabel: {
      defaultProps: { shrink: true },
      styleOverrides: {
        root: {
          position: 'relative', transform: 'none', marginBottom: 6, fontSize: '0.9rem', fontWeight: 650, color: colors.text, maxWidth: '100%',
          '&.Mui-focused': { color: colors.text },
        },
      },
    },
    MuiOutlinedInput: {
      styleOverrides: {
        root: {
          backgroundColor: colors.field,
          borderRadius: 14,
          '& .MuiOutlinedInput-notchedOutline': { borderColor: 'rgba(199, 203, 234, 0.28)', top: 0, '& legend': { display: 'none' } },
          '&:hover:not(.Mui-focused):not(.Mui-error) .MuiOutlinedInput-notchedOutline': { borderColor: 'rgba(199, 203, 234, 0.5)' },
          '&.Mui-focused:not(.Mui-error)': { boxShadow: '0 0 0 4px rgba(124, 92, 255, 0.25)' },
          '&.Mui-focused:not(.Mui-error) .MuiOutlinedInput-notchedOutline': { borderColor: '#9A82FF' },
          '& .MuiInputAdornment-root': { color: colors.textMuted },
        },
        input: {
          '&::placeholder': { color: colors.textMuted, opacity: 0.8 },
          // Browsers paint saved sign-in details in light yellow; keep them readable on navy.
          '&:-webkit-autofill': { WebkitTextFillColor: colors.text, WebkitBoxShadow: '0 0 0 100px #121A52 inset', caretColor: colors.text },
        },
      },
    },
    MuiCheckbox: { styleOverrides: { root: { color: colors.textMuted, '&.Mui-checked': { color: '#9A82FF' } } } },
    MuiTab: { styleOverrides: { root: { '&.Mui-selected': { color: colors.violetText } } } },
    MuiListItemButton: {
      styleOverrides: {
        root: {
          borderRadius: 12,
          marginInline: 8,
          marginBlock: 1,
          paddingBlock: 6,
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
        root: { height: 8, borderRadius: 999, backgroundColor: colors.track },
        bar: { borderRadius: 999 },
      },
    },
    MuiAlert: {
      styleOverrides: { root: { borderRadius: 14, color: colors.text } },
      variants: (['success', 'info', 'warning', 'error'] as const).map((severity) => ({
        props: { severity },
        style: ({ theme: t }: { theme: Theme }) => ({
          backgroundColor: alpha(t.palette[severity].main, 0.14), border: `1px solid ${alpha(t.palette[severity].main, 0.45)}`,
          '& .MuiAlert-icon': { color: t.palette[severity].main },
        }),
      })),
    },
    MuiAccordion: {
      styleOverrides: { root: { borderRadius: 14, '&::before': { display: 'none' }, '&:first-of-type, &:last-of-type': { borderRadius: 14 } } },
    },
  },
})
