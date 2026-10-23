import { afterEach, expect, test, vi } from 'vitest'
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import InventoryPage from '../src/InventoryPage'

afterEach(() => { cleanup(); vi.unstubAllGlobals() })
const json = (body: object, status = 200) => ({ ok: status >= 200 && status < 300, status, json: async () => body })
const item = { id: 'item-1', sku: 'RAW-1', name: 'Material', baseUnitId: 'unit-1', baseUnitCode: 'KG', isActive: true }
const warehouse = { id: 'warehouse-1', code: 'MAIN', name: 'Main', isActive: true }
const empty = { items: [], total: 0, page: 1, pageSize: 20 }

test('viewer reads balances without stock write controls', async () => {
  vi.stubGlobal('fetch', vi.fn(async (url: string) => {
    if (url.startsWith('/api/catalog/items?')) return json({ ...empty, items: [item] })
    if (url.startsWith('/api/catalog/warehouses?')) return json({ ...empty, items: [warehouse] })
    if (url.startsWith('/api/inventory/balances?')) return json({ ...empty, items: [{ itemId: item.id, sku: item.sku, warehouseId: warehouse.id, warehouseCode: warehouse.code, unitId: 'unit-1', unitCode: 'KG', onHand: '10', reserved: '2', available: '8' }] })
    return json(empty)
  }))
  render(<InventoryPage canWrite={false} />)
  expect(await screen.findByText('RAW-1')).toBeTruthy()
  fireEvent.click(screen.getByRole('button', { name: 'Post stock' }))
  expect(screen.getByText('Viewer access is read only.')).toBeTruthy()
  expect(screen.queryByRole('button', { name: 'Review and post' })).toBeNull()
})

test('admin receipt sends CSRF and displays server result', async () => {
  const fetchMock = vi.fn(async (url: string, options?: RequestInit) => {
    if (url.startsWith('/api/catalog/items?')) return json({ ...empty, items: [item] })
    if (url.startsWith('/api/catalog/warehouses?')) return json({ ...empty, items: [warehouse] })
    if (url === '/api/auth/csrf') return json({ token: 'inventory-csrf' })
    if (url === '/api/inventory/receipts' && options?.method === 'POST') return json({ id: 'operation-1', idempotencyKey: 'request-1', kind: 'Receipt', entries: [], balances: [{ sku: 'RAW-1', warehouseCode: 'MAIN', available: '5', unitCode: 'KG' }], reservation: null })
    return json(empty)
  })
  vi.stubGlobal('fetch', fetchMock)
  vi.stubGlobal('confirm', vi.fn(() => true))
  render(<InventoryPage canWrite />)
  fireEvent.click(screen.getByRole('button', { name: 'Post stock' }))
  await screen.findByRole('option', { name: 'RAW-1 — Material' })
  fireEvent.change(screen.getByLabelText('Item'), { target: { value: 'item-1' } })
  fireEvent.change(screen.getByLabelText('Warehouse'), { target: { value: 'warehouse-1' } })
  fireEvent.change(screen.getByLabelText(/Quantity/), { target: { value: '5.000000' } })
  fireEvent.click(screen.getByRole('button', { name: 'Review and post' }))
  expect(await screen.findByText(/Receipt completed/)).toBeTruthy()
  const call = fetchMock.mock.calls.find(([url, options]) => url === '/api/inventory/receipts' && options?.method === 'POST')
  expect(call?.[1]?.headers).toMatchObject({ 'X-CSRF-TOKEN': 'inventory-csrf' })
  expect(JSON.parse(call?.[1]?.body as string)).toMatchObject({ itemId: 'item-1', warehouseId: 'warehouse-1', unitId: 'unit-1', quantity: '5.000000' })
  await waitFor(() => expect(screen.getByRole('button', { name: 'Review and post' })).toBeTruthy())
})

test('retry after an ambiguous response keeps the idempotency key', async () => {
  let attempts = 0
  const keys: string[] = []
  const fetchMock = vi.fn(async (url: string, options?: RequestInit) => {
    if (url.startsWith('/api/catalog/items?')) return json({ ...empty, items: [item] })
    if (url.startsWith('/api/catalog/warehouses?')) return json({ ...empty, items: [warehouse] })
    if (url === '/api/auth/csrf') return json({ token: 'inventory-csrf' })
    if (url === '/api/inventory/receipts' && options?.method === 'POST') {
      keys.push((JSON.parse(options.body as string) as { idempotencyKey: string }).idempotencyKey)
      attempts++
      return attempts === 1 ? json({ title: 'Temporary connection error' }, 503)
        : json({ id: 'operation-2', idempotencyKey: keys[0], kind: 'Receipt', entries: [], balances: [], reservation: null })
    }
    return json(empty)
  })
  vi.stubGlobal('fetch', fetchMock)
  vi.stubGlobal('confirm', vi.fn(() => true))
  render(<InventoryPage canWrite />)
  fireEvent.click(screen.getByRole('button', { name: 'Post stock' }))
  await screen.findByRole('option', { name: 'RAW-1 — Material' })
  fireEvent.change(screen.getByLabelText('Item'), { target: { value: 'item-1' } })
  fireEvent.change(screen.getByLabelText('Warehouse'), { target: { value: 'warehouse-1' } })
  fireEvent.change(screen.getByLabelText('Quantity'), { target: { value: '2' } })
  fireEvent.click(screen.getByRole('button', { name: 'Review and post' }))
  expect(await screen.findByRole('alert')).toHaveProperty('textContent', 'Temporary connection error')
  fireEvent.click(screen.getByRole('button', { name: 'Review and post' }))
  expect(await screen.findByText(/Receipt completed/)).toBeTruthy()
  expect(keys).toHaveLength(2)
  expect(keys[0]).toBe(keys[1])
})
