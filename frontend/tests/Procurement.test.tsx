import { afterEach, expect, test, vi } from 'vitest'
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import ProcurementPage from '../src/ProcurementPage'

afterEach(() => { cleanup(); vi.unstubAllGlobals() })
const json = (body: object, status = 200) => ({ ok: status >= 200 && status < 300, status, json: async () => body })
const order = { id: 'purchase-1', number: 'PO-1', supplierId: 'supplier-1', supplierCode: 'SUP-1', supplierName: 'Supplier',
  orderDate: '2026-10-23', expectedDate: null, warehouseId: 'warehouse-1', warehouseCode: 'MAIN', currency: 'TRY',
  totalAmount: '20.0000', status: 'Confirmed', description: null,
  lines: [{ id: 'line-1', position: 1, itemId: 'item-1', sku: 'RAW-1', unitId: 'unit-1', unitCode: 'KG',
    quantity: '10.000000', receivedQuantity: '0.000000', remainingQuantity: '10.000000', unitPrice: '2.0000', lineTotal: '20.0000' }],
  events: [{ id: 'event-1', kind: 'Confirmed', occurredAtUtc: '2026-10-23T00:00:00Z', receiptReference: null, inventoryOperationIds: [] }] }
const page = { items: [order], total: 1, page: 1, pageSize: 10 }

test('viewer filters and sees receipt history without write actions', async () => {
  vi.stubGlobal('fetch', vi.fn(async (url: string) => url.startsWith('/api/purchase-orders/?') ? json(page) : json(order)))
  render(<ProcurementPage canWrite={false} />)
  fireEvent.change(screen.getByLabelText('Purchase status'), { target: { value: 'Confirmed' } })
  fireEvent.click(await screen.findByRole('button', { name: 'View' }))
  expect(await screen.findByText('Lines and receipts')).toBeTruthy()
  expect(screen.getByText('RAW-1')).toBeTruthy()
  expect(screen.queryByRole('button', { name: 'Post receipt' })).toBeNull()
  expect(screen.queryByRole('button', { name: 'New purchase order' })).toBeNull()
})

test('admin receipt sends CSRF and retains idempotency key on retry', async () => {
  const keys: string[] = []
  let attempts = 0
  const fetchMock = vi.fn(async (url: string, options?: RequestInit) => {
    if (url === '/api/auth/csrf') return json({ token: 'buy-csrf' })
    if (url === '/api/purchase-orders/purchase-1/receive' && options?.method === 'POST') {
      keys.push((JSON.parse(options.body as string) as { idempotencyKey: string }).idempotencyKey)
      attempts++
      return attempts === 1 ? json({ title: 'Temporary error' }, 503)
        : json({ ...order, status: 'Received', lines: [{ ...order.lines[0], receivedQuantity: '10.000000', remainingQuantity: '0.000000' }] })
    }
    if (url === '/api/purchase-orders/purchase-1') return json(order)
    return json(page)
  })
  vi.stubGlobal('fetch', fetchMock)
  vi.stubGlobal('confirm', vi.fn(() => true))
  render(<ProcurementPage canWrite />)
  fireEvent.click(await screen.findByRole('button', { name: 'View' }))
  fireEvent.change(await screen.findByLabelText('Receipt reference'), { target: { value: 'REC-1' } })
  fireEvent.change(screen.getByLabelText('Receive RAW-1'), { target: { value: '10' } })
  fireEvent.click(screen.getByRole('button', { name: 'Post receipt' }))
  expect(await screen.findByRole('alert')).toHaveProperty('textContent', 'Temporary error')
  fireEvent.click(screen.getByRole('button', { name: 'Post receipt' }))
  await waitFor(() => expect(keys).toHaveLength(2))
  expect(keys[0]).toBe(keys[1])
  const call = fetchMock.mock.calls.find(([url, options]) => url === '/api/purchase-orders/purchase-1/receive' && options?.method === 'POST')
  expect(call?.[1]?.headers).toMatchObject({ 'X-CSRF-TOKEN': 'buy-csrf' })
  expect(JSON.parse(call?.[1]?.body as string)).toMatchObject({ reference: 'REC-1', lines: [{ lineId: 'line-1', quantity: '10' }] })
})
