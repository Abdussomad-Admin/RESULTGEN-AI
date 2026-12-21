import { useState } from 'react'
import { useMutation, useQueryClient } from '@tanstack/react-query'
import { ApiError } from '../api/client'

/**
 * Wraps a save call: tracks busy state, turns API validation errors into per-field messages, and
 * refreshes the given queries on success.
 */
export function useFormMutation<TInput, TResult>(
  mutationFn: (input: TInput) => Promise<TResult>,
  invalidate: string[][],
  onSuccess?: (result: TResult) => void,
) {
  const queryClient = useQueryClient()
  const [fieldErrors, setFieldErrors] = useState<Record<string, string>>({})
  const [error, setError] = useState<string | null>(null)

  const mutation = useMutation({
    mutationFn,
    onMutate: () => {
      setFieldErrors({})
      setError(null)
    },
    onSuccess: async (result) => {
      // Every save can change dashboard counts, so refresh them too.
      await Promise.all([...invalidate, ['dashboard']].map((queryKey) => queryClient.invalidateQueries({ queryKey })))
      onSuccess?.(result)
    },
    onError: (err) => {
      if (err instanceof ApiError) {
        const fields = err.fieldErrors()
        setFieldErrors(fields)
        setError(Object.keys(fields).length > 0 ? 'Please correct the highlighted fields.' : err.message)
      } else {
        setError('Could not reach the server.')
      }
    },
  })

  return {
    submit: mutation.mutate,
    busy: mutation.isPending,
    fieldErrors,
    error,
    reset: () => {
      setFieldErrors({})
      setError(null)
    },
  }
}
