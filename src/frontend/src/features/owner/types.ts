import type { components } from '@/shared/api'

/** The owner's daily metrics (api-contract.md §17, ADR-0046). */
export type OwnerMetrics = components['schemas']['OwnerMetricsDto']
export type OwnerMetricsDay = components['schemas']['OwnerMetricsDayDto']
export type OwnerMetricsCounts = components['schemas']['OwnerMetricsCountsDto']
