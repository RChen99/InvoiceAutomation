import { useCallback, useEffect, useState } from 'react'
import { mismatchTypes, type Mismatch, type MismatchPage, type Run } from './types'

const pageSize = 25

export default function App() {
  const [runs, setRuns] = useState<Run[]>([])
  const [selectedRunId, setSelectedRunId] = useState<number | null>(null)
  const [typeFilter, setTypeFilter] = useState('')
  const [page, setPage] = useState(1)
  const [mismatches, setMismatches] = useState<MismatchPage | null>(null)
  const [selectedMismatch, setSelectedMismatch] = useState<Mismatch | null>(null)
  const [note, setNote] = useState('')
  const [error, setError] = useState('')
  const [busy, setBusy] = useState(false)

  const selectedRun = runs.find((run) => run.runId === selectedRunId) ?? null

  const loadRuns = useCallback(async () => {
    const response = await fetch('/api/runs')
    if (!response.ok) {
      throw new Error('The run list could not be loaded.')
    }
    const body = (await response.json()) as Run[]
    setRuns(body)
    setSelectedRunId((current) => current ?? body[0]?.runId ?? null)
  }, [])

  const loadMismatches = useCallback(async () => {
    if (selectedRunId === null) {
      setMismatches(null)
      return
    }
    const type = typeFilter ? `&type=${encodeURIComponent(typeFilter)}` : ''
    const response = await fetch(
      `/api/runs/${selectedRunId}/mismatches?page=${page}&pageSize=${pageSize}${type}`,
    )
    if (!response.ok) {
      throw new Error('The mismatches could not be loaded.')
    }
    setMismatches((await response.json()) as MismatchPage)
  }, [page, selectedRunId, typeFilter])

  useEffect(() => {
    loadRuns().catch((reason: unknown) => setError(message(reason)))
  }, [loadRuns])

  useEffect(() => {
    loadMismatches().catch((reason: unknown) => setError(message(reason)))
  }, [loadMismatches])

  async function rerun() {
    if (selectedRunId === null) {
      return
    }
    setBusy(true)
    setError('')
    try {
      const response = await fetch(`/api/runs/${selectedRunId}/rerun`, { method: 'POST' })
      if (!response.ok) {
        throw new Error('The rerun failed.')
      }
      await loadRuns()
      await loadMismatches()
    } catch (reason: unknown) {
      setError(message(reason))
    } finally {
      setBusy(false)
    }
  }

  async function markReviewed() {
    if (selectedRunId === null || selectedMismatch === null) {
      return
    }
    if (note.trim().length === 0) {
      setError('Write a note before marking the mismatch reviewed.')
      return
    }
    setBusy(true)
    setError('')
    try {
      const response = await fetch(
        `/api/runs/${selectedRunId}/mismatches/${selectedMismatch.mismatchId}/review`,
        {
          method: 'POST',
          headers: { 'Content-Type': 'application/json' },
          body: JSON.stringify({ note }),
        },
      )
      if (!response.ok) {
        throw new Error('The review could not be saved.')
      }
      setNote('')
      await loadMismatches()
    } catch (reason: unknown) {
      setError(message(reason))
    } finally {
      setBusy(false)
    }
  }

  const totalPages = Math.max(1, Math.ceil((mismatches?.total ?? 0) / pageSize))
  const exportHref = selectedRunId === null
    ? undefined
    : `/api/runs/${selectedRunId}/mismatches/export${typeFilter ? `?type=${encodeURIComponent(typeFilter)}` : ''}`

  return (
    <main>
      <header>
        <div>
          <p className="eyebrow">Invoice comparison</p>
          <h1>Billed against paid</h1>
        </div>
      </header>

      {error ? <p className="banner">{error}</p> : null}

      <section>
        <h2>Runs</h2>
        <div className="table-wrap">
          <table>
            <thead>
              <tr>
                <th>Name</th>
                <th>Status</th>
                <th>Billed</th>
                <th>Paid</th>
                <th>Rejected</th>
                <th>Mismatches</th>
                <th>Time</th>
              </tr>
            </thead>
            <tbody>
              {runs.length === 0 ? (
                <tr>
                  <td colSpan={7}>No runs yet. Put a file pair in the Incoming folder.</td>
                </tr>
              ) : (
                runs.map((run) => (
                  <tr
                    key={run.runId}
                    className={run.runId === selectedRunId ? 'selected' : ''}
                    onClick={() => {
                      setSelectedRunId(run.runId)
                      setPage(1)
                      setSelectedMismatch(null)
                    }}
                  >
                    <td>{run.name}</td>
                    <td><span className={`status ${run.status.toLowerCase()}`}>{run.status}</span></td>
                    <td>{run.billedRowCount.toLocaleString()}</td>
                    <td>{run.paidRowCount.toLocaleString()}</td>
                    <td>{run.rejectedRowCount.toLocaleString()}</td>
                    <td>{run.mismatchCount.toLocaleString()}</td>
                    <td>{formatDuration(run.elapsedMilliseconds)}</td>
                  </tr>
                ))
              )}
            </tbody>
          </table>
        </div>
        {selectedRun?.errorMessage ? <p className="banner">{selectedRun.errorMessage}</p> : null}
      </section>

      <section>
        <div className="toolbar">
          <h2>Mismatches</h2>
          <label>
            Filter
            <select
              value={typeFilter}
              onChange={(event) => {
                setTypeFilter(event.target.value)
                setPage(1)
              }}
            >
              <option value="">All types</option>
              {mismatchTypes.map((type) => (
                <option key={type} value={type}>{labelType(type)}</option>
              ))}
            </select>
          </label>
          <button type="button" onClick={rerun} disabled={busy || selectedRunId === null}>Rerun</button>
          <a className={exportHref ? '' : 'disabled'} href={exportHref}>Export</a>
        </div>

        <div className="table-wrap">
          <table>
            <thead>
              <tr>
                <th>Invoice</th>
                <th>Reason</th>
                <th>Billed</th>
                <th>Paid</th>
                <th>Reviewed</th>
              </tr>
            </thead>
            <tbody>
              {(mismatches?.items.length ?? 0) === 0 ? (
                <tr>
                  <td colSpan={5}>No mismatches for this filter.</td>
                </tr>
              ) : (
                mismatches!.items.map((item) => (
                  <tr
                    key={item.mismatchId}
                    className={item.mismatchId === selectedMismatch?.mismatchId ? 'selected' : ''}
                    onClick={() => {
                      setSelectedMismatch(item)
                      setNote(item.reviewNote ?? '')
                    }}
                  >
                    <td>{item.invoiceId}</td>
                    <td>
                      <strong>{labelType(item.mismatchType)}</strong>
                      <span className="reason">{item.reason}</span>
                    </td>
                    <td>{sideText(item, 'billed')}</td>
                    <td>{sideText(item, 'paid')}</td>
                    <td>{item.reviewed ? 'Yes' : 'No'}</td>
                  </tr>
                ))
              )}
            </tbody>
          </table>
        </div>

        <div className="pager">
          <button type="button" disabled={page <= 1} onClick={() => setPage((current) => current - 1)}>Previous</button>
          <span>Page {page} of {totalPages}</span>
          <button type="button" disabled={page >= totalPages} onClick={() => setPage((current) => current + 1)}>Next</button>
        </div>

        <form
          className="review"
          onSubmit={(event) => {
            event.preventDefault()
            void markReviewed()
          }}
        >
          <label>
            Review note
            <textarea
              value={note}
              onChange={(event) => setNote(event.target.value)}
              placeholder={selectedMismatch ? 'Why this mismatch is accepted or still open' : 'Select a mismatch first'}
              disabled={selectedMismatch === null}
            />
          </label>
          <button type="submit" disabled={busy || selectedMismatch === null}>Mark reviewed</button>
        </form>
      </section>
    </main>
  )
}

function sideText(item: Mismatch, side: 'billed' | 'paid') {
  const customer = side === 'billed' ? item.billedCustomerId : item.paidCustomerId
  const amount = side === 'billed' ? item.billedAmount : item.paidAmount
  const date = side === 'billed' ? item.billedDate : item.paidDate
  const status = side === 'billed' ? item.billedStatus : item.paidStatus
  if (!customer && amount === null && !date && !status) {
    return '—'
  }
  const money = amount === null ? '—' : amount.toLocaleString(undefined, { minimumFractionDigits: 2, maximumFractionDigits: 2 })
  return `${customer ?? '—'} · ${money} · ${date ?? '—'} · ${status ?? '—'}`
}

function labelType(type: string) {
  switch (type) {
    case 'MissingFromBilled': return 'Missing from billed'
    case 'MissingFromPaid': return 'Missing from paid'
    case 'DuplicateId': return 'Duplicate id'
    case 'DifferentCustomer': return 'Different customer'
    case 'DifferentAmount': return 'Different amount'
    case 'DifferentDate': return 'Different date'
    case 'DifferentStatus': return 'Different status'
    default: return type
  }
}

function formatDuration(milliseconds: number | null) {
  if (milliseconds === null) {
    return '—'
  }
  const seconds = Math.round(milliseconds / 1000)
  if (seconds < 60) {
    return `${seconds}s`
  }
  return `${Math.floor(seconds / 60)}m ${seconds % 60}s`
}

function message(reason: unknown) {
  return reason instanceof Error ? reason.message : 'Something went wrong.'
}
