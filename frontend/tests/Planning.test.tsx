import { afterEach, expect, test, vi } from 'vitest'
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import PlanningPage from '../src/PlanningPage'

afterEach(() => { cleanup(); vi.unstubAllGlobals() })
const json = (body: object, status = 200) => ({ ok: status >= 200 && status < 300, status, json: async () => body })
const run = { id: 'run-1', startDate: '2026-11-01', endDate: '2026-11-30', poolWarehouses: false,
  algorithmVersion: 'M7-1', sourceHash: 'abc123', actorUserId: 'admin-1', createdAtUtc: '2026-10-23T12:00:00Z',
  bucketCount: 1, recommendationCount: 1, warningCount: 0 }
const item = { id: 'item-1', sku: 'RAW-1', name: 'Raw', isActive: true }
const recommendation = { id: 'rec-1', kind: 'Purchase', itemId: 'item-1', sku: 'RAW-1', warehouseId: 'warehouse-1',
  warehouseCode: 'MAIN', unitCode: 'KG', quantity: '12', needDate: '2026-11-20', releaseDate: '2026-11-15',
  bomCode: null, bomVersion: null, supplierCode: 'SUP-1', reason: 'Demand',
  pegging: [{ sourceType: 'SalesOrder', reference: 'SO-1', sourceId: 'line-1', quantity: '12', path: 'SO-1 -> FIN -> RAW-1' }] }
const page = <T,>(items: T[]) => ({ items, total: items.length, page: 1, pageSize: 20 })

test('viewer opens a saved plan and traces purchase demand without write controls', async () => {
  vi.stubGlobal('fetch', vi.fn(async (url: string) => {
    if (url.startsWith('/api/planning/runs/run-1/recommendations')) return json(page([recommendation]))
    if (url.startsWith('/api/planning/runs/run-1/buckets')) return json(page([]))
    if (url.startsWith('/api/planning/runs')) return json(page([run]))
    if (url.startsWith('/api/catalog/items')) return json(page([item]))
    return json(page([]))
  }))
  render(<PlanningPage canWrite={false} />)
  fireEvent.click(await screen.findByRole('button', { name: 'View' }))
  fireEvent.click(screen.getByRole('tab', { name: 'Purchase proposals' }))
  expect(await screen.findByText(/SO-1 -> FIN -> RAW-1/)).toBeTruthy()
  expect(screen.queryByRole('button', { name: 'Run MRP' })).toBeNull()
  expect(screen.queryByRole('button', { name: 'Save policy' })).toBeNull()
})

test('admin runs planning and updates lead time with CSRF', async () => {
  const writes: { url: string; options?: RequestInit }[] = []
  vi.stubGlobal('fetch', vi.fn(async (url: string, options?: RequestInit) => {
    if (url === '/api/auth/csrf') return json({ token: 'plan-csrf' })
    if (options?.method === 'POST' || options?.method === 'PUT') {
      writes.push({ url, options })
      return url.endsWith('/runs') ? json(run, 201) : json({ itemId: 'item-1', purchaseLeadDays: 5,
        productionLeadDays: null, preferredSupplierId: null, updatedAtUtc: '2026-10-23T12:00:00Z' })
    }
    if (url.startsWith('/api/planning/policies/item-1')) return json({ itemId: 'item-1', purchaseLeadDays: null,
      productionLeadDays: null, preferredSupplierId: null, updatedAtUtc: '2026-10-23T12:00:00Z' })
    if (url.startsWith('/api/catalog/items')) return json(page([item]))
    if (url.startsWith('/api/planning/runs')) return json(page([]))
    return json(page([]))
  }))
  render(<PlanningPage canWrite />)
  fireEvent.click(screen.getByRole('button', { name: 'Run MRP' }))
  await waitFor(() => expect(writes).toHaveLength(1))
  expect(writes[0].options?.headers).toMatchObject({ 'X-CSRF-TOKEN': 'plan-csrf' })
  fireEvent.change(screen.getByLabelText('Planning item'), { target: { value: 'item-1' } })
  fireEvent.change(await screen.findByLabelText('Purchase lead days'), { target: { value: '5' } })
  fireEvent.click(screen.getByRole('button', { name: 'Save policy' }))
  await waitFor(() => expect(writes).toHaveLength(2))
  expect(writes[1].options?.headers).toMatchObject({ 'X-CSRF-TOKEN': 'plan-csrf' })
  expect(JSON.parse(writes[1].options?.body as string)).toMatchObject({ purchaseLeadDays: 5 })
})
