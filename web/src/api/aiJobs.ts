import { ApiError, api } from './client'

export type AiJobStatus = 'Queued' | 'Running' | 'Succeeded' | 'Failed'
export type AiJob = {
  id: string
  kind: 'TeacherIntervention' | 'ParentReport' | 'Orchestration'
  status: AiJobStatus
  createdAt: string
  startedAt: string | null
  finishedAt: string | null
  resultId: string | null
  error: string | null
  errorStatus: number | null
}

const sleep = (ms: number) => new Promise((resolve) => setTimeout(resolve, ms))

/**
 * Queues an AI request (ADR-0013) and checks every 3 seconds until it finishes. Returns the id of the created
 * recommendation or parent report; throws an ApiError with the job's message if it failed. Checks (no data,
 * not configured, rate limit) fail at once, before anything is queued.
 */
export async function runAiJob(path: string, body: unknown, onStatus?: (status: AiJobStatus) => void): Promise<string> {
  let job = await api<AiJob>(path, 'POST', body)
  const deadline = Date.now() + 5 * 60 * 1000
  while (job.status === 'Queued' || job.status === 'Running') {
    onStatus?.(job.status)
    if (Date.now() > deadline) throw new ApiError(504, { detail: 'The AI request is taking unusually long. Check AI reviews in a few minutes.' })
    await sleep(3000)
    job = await api<AiJob>(`/api/v1/ai/jobs/${job.id}`)
  }
  if (job.status === 'Failed' || !job.resultId) {
    throw new ApiError(job.errorStatus ?? 502, { status: job.errorStatus ?? 502, detail: job.error ?? 'The AI request failed.' })
  }
  return job.resultId
}
