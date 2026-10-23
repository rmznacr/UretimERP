import { afterEach, expect, test, vi } from 'vitest'
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import CustomersPage from '../src/CustomersPage'
import SalesOrdersPage from '../src/SalesOrdersPage'

afterEach(() => { cleanup(); vi.unstubAllGlobals() })
const json = (body: object, status = 200) => ({ ok: status >= 200 && status < 300, status, json: async () => body })
const customer = { id: 'customer-1', code: 'CUS-1', companyName: 'Customer', contactName: 'Buyer', email: null, phone: null, isActive: true }
const order = { id: 'sales-1', number: 'SO-1', customerId: 'customer-1', customerCode: 'CUS-1', customerName: 'Customer',
  orderDate: '2026-10-23', expectedDate: null, warehouseId: 'warehouse-1', warehouseCode: 'MAIN', currency: 'TRY',
  totalAmount: '20.0000', status: 'Confirmed', description: null,
  lines: [{ id: 'line-1', position: 1, itemId: 'item-1', sku: 'FIN-1', unitId: 'unit-1', unitCode: 'EA', quantity: '10',
    allocatedQuantity: '4', shippedQuantity: '0', openDemand: '6', remainingQuantity: '10', unitPrice: '2', lineTotal: '20', allocations: [] }],
  events: [{ id: 'event-1', kind: 'Confirmed', occurredAtUtc: '2026-10-23T00:00:00Z', shipmentReference: null, inventoryOperationIds: [] }] }

test('viewer reads customers and orders without mutation actions', async () => {
  vi.stubGlobal('fetch', vi.fn(async (url: string) => url.startsWith('/api/customers/') ? json({ items: [customer], total: 1, page: 1, pageSize: 10 })
    : url.startsWith('/api/sales-orders/?') ? json({ items: [order], total: 1, page: 1, pageSize: 10 }) : json(order)))
  render(<CustomersPage canWrite={false} />)
  expect(await screen.findByText('Customer')).toBeTruthy()
  expect(screen.queryByRole('button', { name: 'New customer' })).toBeNull()
  cleanup()
  render(<SalesOrdersPage canWrite={false} />)
  fireEvent.click(await screen.findByRole('button', { name: 'View' }))
  expect(await screen.findByText('Lines, demand and shipments')).toBeTruthy()
  expect(screen.queryByRole('button', { name: 'Post shipment' })).toBeNull()
})

test('admin shipment uses CSRF and preserves retry key', async () => {
  const keys: string[] = []
  let attempts = 0
  const fetchMock = vi.fn(async (url: string, options?: RequestInit) => {
    if (url === '/api/auth/csrf') return json({ token: 'sales-csrf' })
    if (url === '/api/sales-orders/sales-1/ship' && options?.method === 'POST') {
      keys.push((JSON.parse(options.body as string) as { idempotencyKey: string }).idempotencyKey)
      attempts++
      return attempts === 1 ? json({ title: 'Temporary error' }, 503) : json({ ...order, status: 'PartiallyShipped' })
    }
    if (url === '/api/sales-orders/sales-1') return json(order)
    return json({ items: [order], total: 1, page: 1, pageSize: 10 })
  })
  vi.stubGlobal('fetch', fetchMock)
  vi.stubGlobal('confirm', vi.fn(() => true))
  render(<SalesOrdersPage canWrite />)
  fireEvent.click(await screen.findByRole('button', { name: 'View' }))
  fireEvent.change(await screen.findByLabelText('Shipment reference'), { target: { value: 'SHIP-1' } })
  fireEvent.change(screen.getByLabelText('Ship FIN-1'), { target: { value: '2' } })
  fireEvent.click(screen.getByRole('button', { name: 'Post shipment' }))
  expect(await screen.findByRole('alert')).toHaveProperty('textContent', 'Temporary error')
  fireEvent.click(screen.getByRole('button', { name: 'Post shipment' }))
  await waitFor(() => expect(keys).toHaveLength(2))
  expect(keys[0]).toBe(keys[1])
  const call = fetchMock.mock.calls.find(([url, options]) => url === '/api/sales-orders/sales-1/ship' && options?.method === 'POST')
  expect(call?.[1]?.headers).toMatchObject({ 'X-CSRF-TOKEN': 'sales-csrf' })
})

test('admin creates customer with CSRF and refreshes the list', async () => {
  let created = false
  const fetchMock = vi.fn(async (url: string, options?: RequestInit) => {
    if (url === '/api/auth/csrf') return json({ token: 'customer-csrf' })
    if (url === '/api/customers/' && options?.method === 'POST') { created = true; return json(customer, 201) }
    return json({ items: created ? [customer] : [], total: created ? 1 : 0, page: 1, pageSize: 10 })
  })
  vi.stubGlobal('fetch', fetchMock)
  render(<CustomersPage canWrite />)
  fireEvent.click(await screen.findByRole('button', { name: 'New customer' }))
  fireEvent.change(screen.getByLabelText('Code'), { target: { value: 'CUS-1' } })
  fireEvent.change(screen.getByLabelText('Company name'), { target: { value: 'Customer' } })
  fireEvent.click(screen.getByRole('button', { name: 'Save customer' }))
  await waitFor(() => expect(screen.getByText('Customer')).toBeTruthy())
  const call = fetchMock.mock.calls.find(([url, options]) => url === '/api/customers/' && options?.method === 'POST')
  expect(call?.[1]?.headers).toMatchObject({ 'X-CSRF-TOKEN': 'customer-csrf' })
})
