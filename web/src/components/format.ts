/** Two-letter initials, skipping titles such as "Mrs." */
export function initials(name: string): string {
  const parts = name.split(/\s+/).filter((p) => /^[A-Za-z]/.test(p) && !/^(Mr|Mrs|Ms|Dr)\.?$/i.test(p))
  return ((parts[0]?.[0] ?? '') + (parts[1]?.[0] ?? '')).toUpperCase() || '?'
}

/**
 * "18 Dec 2026" in the browser's locale, from an ISO date (yyyy-mm-dd, read as a local calendar date)
 * or a full timestamp (2026-12-21T18:30:00+00:00, shown in local time).
 */
export function formatDate(iso: string | null | undefined): string | null {
  if (!iso) return null
  const date = /^\d{4}-\d{2}-\d{2}$/.test(iso) ? new Date(`${iso}T00:00:00`) : new Date(iso)
  return Number.isNaN(date.getTime()) ? null : date.toLocaleDateString(undefined, { day: 'numeric', month: 'short', year: 'numeric' })
}

export function greeting(now: Date = new Date()): string {
  const hour = now.getHours()
  if (hour < 12) return 'Good morning'
  if (hour < 17) return 'Good afternoon'
  return 'Good evening'
}
