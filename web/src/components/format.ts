/** Two-letter initials, skipping titles such as "Mrs." */
export function initials(name: string): string {
  const parts = name.split(/\s+/).filter((p) => /^[A-Za-z]/.test(p) && !/^(Mr|Mrs|Ms|Dr)\.?$/i.test(p))
  return ((parts[0]?.[0] ?? '') + (parts[1]?.[0] ?? '')).toUpperCase() || '?'
}

/** "18 Dec 2026" from an ISO date (yyyy-mm-dd), in the browser's locale. */
export function formatDate(iso: string | null | undefined): string | null {
  if (!iso) return null
  return new Date(`${iso}T00:00:00`).toLocaleDateString(undefined, { day: 'numeric', month: 'short', year: 'numeric' })
}

export function greeting(now: Date = new Date()): string {
  const hour = now.getHours()
  if (hour < 12) return 'Good morning'
  if (hour < 17) return 'Good afternoon'
  return 'Good evening'
}
