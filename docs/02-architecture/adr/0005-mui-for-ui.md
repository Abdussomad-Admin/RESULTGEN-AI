# ADR-0005: MUI as the React component library

**Status:** Accepted
**Date:** 2026-12-21
**Deciders:** Abdulqayyum (with Claude)

## Context
The frontend needs many forms, tables, dialogs and a navigation shell within days, and must meet basic
accessibility (NFR-9: contrast, keyboard navigation, labelled fields).

## Options considered
1. **Hand-written CSS components**: full control, but slow and easy to get accessibility wrong.
2. **Tailwind + headless components (shadcn/ui)**: flexible and modern, but more assembly per screen.
3. **MUI (Material UI)**: complete, mature component set (DataGrid-like tables, dialogs, forms) with
   accessibility built in and good TypeScript types.

## Decision
Use MUI (`@mui/material` with Emotion, `@mui/icons-material`), together with TanStack Query for server
state and React Router for navigation.

## Consequences
- Fast, consistent, accessible screens with little custom CSS.
- Larger JavaScript bundle than a minimal setup; acceptable for an admin-style app.
- Material look by default; a custom theme gives ResultGen its own colours.
