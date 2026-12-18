export type Run = {
  runId: number
  name: string
  status: string
  billedRowCount: number
  paidRowCount: number
  rejectedRowCount: number
  mismatchCount: number
  startedAt: string
  finishedAt: string | null
  errorMessage: string | null
  elapsedMilliseconds: number | null
}

export type Mismatch = {
  mismatchId: number
  invoiceId: string
  mismatchType: string
  reason: string
  billedCustomerId: string | null
  paidCustomerId: string | null
  billedAmount: number | null
  paidAmount: number | null
  billedDate: string | null
  paidDate: string | null
  billedStatus: string | null
  paidStatus: string | null
  duplicateIn: string | null
  reviewed: boolean
  reviewNote: string | null
}

export type MismatchPage = {
  page: number
  pageSize: number
  total: number
  items: Mismatch[]
}

export const mismatchTypes = [
  'MissingFromBilled',
  'MissingFromPaid',
  'DuplicateId',
  'DifferentCustomer',
  'DifferentAmount',
  'DifferentDate',
  'DifferentStatus',
] as const
