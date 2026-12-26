import { useEffect, useMemo, useState } from 'react'
import { useQuery } from '@tanstack/react-query'
import { MenuItem, TextField } from '@mui/material'
import { api } from '../api/client'
import type { AcademicSession, SchoolClass, Subject } from '../api/types'

export type TermOption = { id: string; label: string; academicSessionId: string; isCurrent: boolean }

/** All terms, newest session first, labelled "2026/2027 First term". The current term is selected first. */
export function useTerms() {
  const sessions = useQuery({ queryKey: ['sessions'], queryFn: () => api<AcademicSession[]>('/api/v1/sessions') })
  const terms = useMemo<TermOption[]>(
    () =>
      (sessions.data ?? [])
        .slice()
        .sort((a, b) => b.startDate.localeCompare(a.startDate))
        .flatMap((s) =>
          s.terms.map((t) => ({
            id: t.id,
            label: `${s.name} ${t.name} term`,
            academicSessionId: s.id,
            isCurrent: s.isCurrent && t.isCurrent,
          })),
        ),
    [sessions.data],
  )
  const [termId, setTermId] = useState('')
  useEffect(() => {
    if (!termId && terms.length > 0) setTermId((terms.find((t) => t.isCurrent) ?? terms[0]).id)
  }, [terms, termId])
  return { terms, termId, setTermId, isLoading: sessions.isLoading, error: sessions.error }
}

export function useClasses() {
  return useQuery({ queryKey: ['classes'], queryFn: () => api<SchoolClass[]>('/api/v1/classes') })
}

export function useSubjects() {
  return useQuery({ queryKey: ['subjects'], queryFn: () => api<Subject[]>('/api/v1/subjects') })
}

type Option = { id: string; label: string }

/** A labelled select; "All" is offered when allLabel is given. */
export function SelectField({
  label,
  value,
  options,
  onChange,
  allLabel,
  minWidth = 200,
}: {
  label: string
  value: string
  options: Option[]
  onChange: (value: string) => void
  allLabel?: string
  minWidth?: number
}) {
  return (
    <TextField select size="small" label={label} value={value} onChange={(e) => onChange(e.target.value)} sx={{ minWidth }}
      slotProps={{ select: { displayEmpty: allLabel !== undefined } }}>
      {allLabel !== undefined && <MenuItem value="">{allLabel}</MenuItem>}
      {options.map((o) => (
        <MenuItem key={o.id} value={o.id}>
          {o.label}
        </MenuItem>
      ))}
    </TextField>
  )
}

/** Shows a score without trailing zeros: 12.5, 40, or a dash for "no score". */
export function formatScore(value: number | null | undefined) {
  return value === null || value === undefined ? '—' : String(Number(value.toFixed(2)))
}

/** 1st, 2nd, 3rd, 4th, 11th, 21st... */
export function ordinal(n: number) {
  const tens = n % 100
  const suffix = tens >= 11 && tens <= 13 ? 'th' : ({ 1: 'st', 2: 'nd', 3: 'rd' } as Record<number, string>)[n % 10] ?? 'th'
  return `${n}${suffix}`
}
