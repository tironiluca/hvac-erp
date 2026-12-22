import type { ApiSchemas, Narrow } from '../api/api-types';

/** How a run ended; `Idle` found nothing to look after. */
export type JobOutcome = 'Succeeded' | 'Idle' | 'Failed';

/** Work the server does on its own, and how it last went (`/api/platform/jobs`). */
export type BackgroundJob = Narrow<ApiSchemas['JobStatusDto'], { lastOutcome: JobOutcome | null }>;
