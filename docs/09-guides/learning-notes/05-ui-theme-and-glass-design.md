# Learning note 05: UI theme and "glass" design

*21 December 2026. Decision context: [ADR-0005](../../02-architecture/adr/0005-mui-for-ui.md) (MUI)*

## What it is
The web app uses a dark **glassmorphism** look: content sits on large translucent panels that blur
whatever is behind them, over a dark background with soft coloured glows. The layout follows a
reference the product owner shared (sidebar, greeting, icon tiles, chart cards, gauge, checklist);
colours and content are ResultGen's own.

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
background-color: rgba(255, 255, 255, 0.06);   /* a faint white tint */
border: 1px solid rgba(255, 255, 255, 0.08);   /* light edge, like glass catching light */
backdrop-filter: blur(18px) saturate(140%);    /* blur what is BEHIND the element */
```
`backdrop-filter` makes the browser render everything behind the element into a separate layer, blur it
and composite it back. This happens again whenever the content behind changes or scrolls, and the work grows
with the blurred area and radius. On integrated graphics, many blurred elements make scrolling stutter.

So ResultGen uses blur **only on the big panels** (`<GlassPanel>`: sidebar, main panel, right-column
cards, login card). Smaller cards inside them (`<InsetCard>`) and dialogs use a plain translucent or
opaque fill with no blur. Dialogs and menus are opaque (`#161E3A`) so text over them stays crisp.

## Contrast and accessibility
- WCAG asks for at least **4.5:1** contrast for normal text. On the ink background (`#0B1020`), primary
  text `#F5F7FF` is about 17:1, and secondary text `#AAB3CF` is about 9:1. Translucent panels lighten the
  background slightly, which still leaves a wide margin.
- Colour is never the only signal: progress rows also show the number, and the checklist chips say
  "Fix" or "Open".
- Every icon-only button has an `aria-label`, the gauge has `role="img"` with a text label, and charts
  have the same numbers available elsewhere on the page.
- `*:focus-visible` draws a clear outline for keyboard users. `prefers-reduced-motion` shortens
  animations to almost nothing, and the chart animation is off.

## Layout and responsiveness
- Sidebar: a sticky glass panel at 900 px and wider (MUI `md`); below that it becomes a temporary
  drawer opened from a menu button.
- Dashboard: CSS grid with the main panel plus a 360 px right column at 1200 px and wider (`lg`); below
  that the right column moves under the main panel.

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
