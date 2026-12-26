# Learning note 05: UI theme and "glass" design

*21 December 2026, updated 26 December 2026 for the navy and violet look. Decision context: [ADR-0005](../../02-architecture/adr/0005-mui-for-ui.md) (MUI)*

## What it is
The web app uses a dark **glassmorphism** look: content sits on large translucent panels that blur
whatever is behind them, over deep navy with large blue-to-violet waves. The look and layout follow references the
product owner shared; the content is ResultGen's own. The waves (`Backdrop.tsx`) and the logo (`Logo.tsx`) are
inline SVG, so they need no image download. Pages after sign-in use a dimmer version of the waves.

## Fonts
| Use | Font | Package | Licence |
|---|---|---|---|
| Name and headings | Plus Jakarta Sans | `@fontsource-variable/plus-jakarta-sans` | SIL Open Font License 1.1 |
| Everything else | Inter | `@fontsource-variable/inter` | SIL Open Font License 1.1 |

Figtree and Outfit were the other candidates for headings, under the same licence. Plus Jakarta Sans was picked from
a written description of the reference (a rounded geometric sans, about weight 800). Both fonts are bundled by Vite and
served from our own site, because the security policy allows no outside fonts. `font-display: swap` shows text at once.

## How MUI theming works
`createTheme()` builds one object that every MUI component reads through React context
(`<ThemeProvider theme={theme}>` in `web/src/main.tsx`). It has three useful layers:

1. **Design tokens**: `palette` (colours), `typography` (fonts and sizes), `shape.borderRadius`.
   Changing `palette.primary.main` recolours every primary button, link, focus state and chart that
   uses it.
2. **Component overrides**: `components.MuiButton.styleOverrides.root = { borderRadius: 999 }` turns
   every button into a pill without touching any page. That is why the existing screens (sessions,
   classes, students, ...) changed look without being edited.
3. **Default props**: `components.MuiButton.defaultProps = { disableElevation: true }`.

`CssBaseline` resets browser styles and applies our global rules: the background gradient, tabular
numbers, visible keyboard focus rings and the reduced-motion rule.

```ts
MuiListItemButton: {
  styleOverrides: {
    root: {
      borderRadius: 12,
      '&.active': { backgroundColor: colors.surfaceStrong }, // React Router's NavLink adds "active"
    },
  },
},
```

The theme lives in `web/src/theme/theme.ts`; the `colors` object there is the single source of the palette.

## How the glass effect works, and what it costs
```css
background-color: rgba(20, 28, 80, 0.55);      /* translucent navy */
border: 1px solid rgba(255, 255, 255, 0.12);   /* light edge, like glass catching light */
backdrop-filter: blur(18px) saturate(140%);    /* blur what is BEHIND the element */
```
`backdrop-filter` makes the browser render everything behind the element into a separate layer, blur it
and composite it back. This happens again whenever the content behind changes or scrolls, and the work grows
with the blurred area and radius. On integrated graphics, many blurred elements make scrolling stutter.

So ResultGen uses blur **only on the big panel** (`<GlassPanel>`: the one floating panel around the app, and the
sign-in card). Smaller cards inside them (`<InsetCard>`) and dialogs use a plain translucent or
opaque fill with no blur. Dialogs and menus are opaque (`#111A4D`) so text over them stays crisp.

## Contrast and accessibility
- WCAG asks for at least **4.5:1** contrast for normal text. The hardest place is the brightest wave behind a panel, about
  `#1A3580`. There, main text `#F7F8FF` is 10.6:1, secondary text `#C7CBEA` 7.1:1 and violet links `#B3A5FF` 5.2:1; blue,
  red, amber and teal text are all above 4.5:1. White on the violet button is at least 4.8:1.
- Colour is never the only signal: progress rows also show the number, and the checklist chips say
  "Fix" or "Open".
- Every icon-only button has an `aria-label`, the gauge has `role="img"` with a text label, and charts
  have the same numbers available elsewhere on the page.
- `*:focus-visible` draws a clear outline for keyboard users. `prefers-reduced-motion` shortens
  animations to almost nothing.

## Motion
Cards fade in one after another (300 ms each, 50 ms apart), charts and bars draw once, and big numbers count up in
0.6 seconds (`components/motion.ts`). Each runs only when the element first appears, never when data is
fetched again. Tables and score grids never move. All of it is off when the person's device asks for reduced motion.

## Layout and responsiveness
- One floating panel holds the menu, the page and, on the dashboards, a column of cards.
- Menu: stays in place at 900 px and wider (MUI `md`); below that it becomes a temporary
  drawer opened from a menu button.
- Dashboard: CSS grid with a 320 px right column at 1280 px and wider; below that the cards move under the
  main content. A row of small stat cards comes first.

## Data, not decoration
Every number on the dashboard comes from `GET /api/v1/dashboard/summary`, computed in
`ResultGen.Core.Dashboard.DashboardService` within the user's school and scope (an admin sees the whole
school, a teacher their classes, a parent their children). Term progress and percentages are pure functions
(`DashboardMath`) with unit tests. Nothing is made up for the look.

## Alternatives considered
| Option | Trade-off |
|---|---|
| Tailwind CSS + headless components | Very flexible, but we would restyle every MUI screen by hand |
| A ready-made admin template | Fast, but heavy, generic, and hard to change |
| Plain dark theme without blur | Cheapest to render; we keep it as the fallback where `backdrop-filter` is unsupported (the panels are still readable without it) |
