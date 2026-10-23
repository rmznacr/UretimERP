import { afterEach, expect, test, vi } from 'vitest'
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import ProductionOrdersPage from '../src/ProductionOrdersPage'

afterEach(() => { cleanup(); vi.unstubAllGlobals() })
const json = (body: object, status = 200) => ({ ok: status >= 200 && status < 300, status, json: async () => body })
const order = { id: 'order-1', number: 'WO-1', productId: 'product-1', productSku: 'FIN-1', productUnitCode: 'EA',
  bomId: 'bom-1', bomCode: 'BOM-1', bomVersion: 1, bomBaseQuantity: '1', plannedQuantity: '10', producedQuantity: '0.000000',
  remainingQuantity: '10', sourceWarehouseId: 'source-1', sourceWarehouseCode: 'SRC', targetWarehouseId: 'target-1',
  targetWarehouseCode: 'DST', plannedStartUtc: null, plannedEndUtc: null, actualStartUtc: null, actualEndUtc: null,
  status: 'Draft', description: null, materials: [{ position: 1, itemId: 'raw-1', sku: 'RAW-1', unitCode: 'KG', quantityPerBom: '2' }],
  requirements: [{ itemId: 'raw-1', sku: 'RAW-1', unitCode: 'KG', requiredQuantity: '20', availableQuantity: '25', sufficient: true, reservationId: null }],
  events: [{ id: 'event-1', kind: 'Created', occurredAtUtc: '2026-10-23T00:00:00Z', outputQuantity: null, inventoryOperationIds: [] }] }
const page = { items: [order], total: 1, page: 1, pageSize: 10 }

test('viewer filters and reads material availability without mutation controls', async () => {
  const fetchMock = vi.fn(async (url: string) => url.startsWith('/api/production-orders/?') ? json(page) : json(order))
  vi.stubGlobal('fetch', fetchMock)
  render(<ProductionOrdersPage canWrite={false} />)
  expect(await screen.findByText('WO-1')).toBeTruthy()
  fireEvent.change(screen.getByLabelText('Order status'), { target: { value: 'Draft' } })
  await waitFor(() => expect(fetchMock.mock.calls.some(([url]) => url.includes('status=Draft'))).toBe(true))
  fireEvent.click(screen.getByRole('button', { name: 'View' }))
  expect(await screen.findByText('Material availability')).toBeTruthy()
  expect(screen.getByText('20 KG')).toBeTruthy()
  expect(screen.queryByRole('button', { name: 'Release and reserve' })).toBeNull()
  expect(screen.queryByRole('button', { name: 'New order' })).toBeNull()
})

test('admin releases with CSRF and retains retry key after ambiguous failure', async () => {
  const keys: string[] = []
  let attempts = 0
  const fetchMock = vi.fn(async (url: string, options?: RequestInit) => {
    if (url === '/api/auth/csrf') return json({ token: 'production-csrf' })
    if (url === '/api/production-orders/order-1/release' && options?.method === 'POST') {
      keys.push((JSON.parse(options.body as string) as { idempotencyKey: string }).idempotencyKey)
      attempts++
      return attempts === 1 ? json({ title: 'Temporary error' }, 503) : json({ ...order, status: 'Released' })
    }
    if (url === '/api/production-orders/order-1') return json(order)
    return json(page)
  })
  vi.stubGlobal('fetch', fetchMock)
  vi.stubGlobal('confirm', vi.fn(() => true))
  render(<ProductionOrdersPage canWrite />)
  fireEvent.click(await screen.findByRole('button', { name: 'View' }))
  expect(await screen.findByRole('button', { name: 'Cancel order' })).toBeTruthy()
  fireEvent.click(await screen.findByRole('button', { name: 'Release and reserve' }))
  expect(await screen.findByRole('alert')).toHaveProperty('textContent', 'Temporary error')
  fireEvent.click(screen.getByRole('button', { name: 'Release and reserve' }))
  await waitFor(() => expect(keys).toHaveLength(2))
  expect(keys[0]).toBe(keys[1])
  const call = fetchMock.mock.calls.find(([url, options]) => url === '/api/production-orders/order-1/release' && options?.method === 'POST')
  expect(call?.[1]?.headers).toMatchObject({ 'X-CSRF-TOKEN': 'production-csrf' })
})
