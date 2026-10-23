import { afterEach, expect, test, vi } from 'vitest'
import { cleanup, fireEvent, render, screen, waitFor } from '@testing-library/react'
import App from '../src/App'

afterEach(() => { cleanup(); vi.unstubAllGlobals() })

function json(body: object, status = 200) {
  return { ok: status >= 200 && status < 300, status, json: async () => body }
}

test('shows sign in after unauthenticated session response', async () => {
  vi.stubGlobal('fetch', vi.fn().mockResolvedValue({ status: 401 }))
  render(<App />)
  expect(await screen.findByRole('button', { name: 'Sign in' })).toBeTruthy()
})

test('viewer sees real product list and no create action', async () => {
  vi.stubGlobal('fetch', vi.fn(async (url: string) => {
    if (url === '/api/auth/me') return json({ email: 'viewer@example.test', roles: ['Viewer'] })
    if (url === '/api/catalog/items/1') return json({ id: '1', sku: 'SKU-1', name: 'Material', kind: 'RawMaterial', baseUnitId: 'unit-1', baseUnitCode: 'KG', supplierIds: [], isActive: true })
    if (url.startsWith('/api/catalog/items?')) return json({ items: [{ id: '1', sku: 'SKU-1', name: 'Material', kind: 'RawMaterial', baseUnitCode: 'KG', isActive: true }], total: 1, page: 1, pageSize: 10 })
    return json({ items: [], total: 0, page: 1, pageSize: 100 })
  }))
  render(<App />)
  fireEvent.click(await screen.findByRole('button', { name: 'Products' }))
  expect(await screen.findByText('SKU-1')).toBeTruthy()
  expect(screen.queryByRole('button', { name: 'Add Product' })).toBeNull()
  fireEvent.click(screen.getByRole('button', { name: 'View' }))
  const sku = await screen.findByLabelText('SKU')
  expect(sku.matches(':disabled')).toBe(true)
  expect(screen.queryByRole('button', { name: 'Save' })).toBeNull()
  fireEvent.click(screen.getByRole('button', { name: 'Sales Orders' }))
  expect(await screen.findByText('No sales orders found.')).toBeTruthy()
  expect(screen.queryByRole('button', { name: 'New sales order' })).toBeNull()
})

test('admin creates a warehouse with a CSRF token', async () => {
  let created = false
  const fetchMock = vi.fn(async (url: string, options?: RequestInit) => {
    if (url === '/api/auth/me') return json({ email: 'admin@example.test', roles: ['Admin'] })
    if (url === '/api/auth/csrf') return json({ token: 'test-csrf' })
    if (url === '/api/catalog/warehouses' && options?.method === 'POST') {
      created = true
      return json({ id: '1', code: 'RM', name: 'Raw materials', description: null, isActive: true }, 201)
    }
    if (url.startsWith('/api/catalog/warehouses?')) return json({ items: created ? [{ id: '1', code: 'RM', name: 'Raw materials', isActive: true }] : [], total: created ? 1 : 0, page: 1, pageSize: 10 })
    return json({ title: 'Unexpected request' }, 500)
  })
  vi.stubGlobal('fetch', fetchMock)
  render(<App />)
  fireEvent.click(await screen.findByRole('button', { name: 'Warehouses' }))
  fireEvent.click(await screen.findByRole('button', { name: 'Add Warehouse' }))
  fireEvent.change(screen.getByLabelText('Code'), { target: { value: 'RM' } })
  fireEvent.change(screen.getByLabelText('Name'), { target: { value: 'Raw materials' } })
  fireEvent.click(screen.getByRole('button', { name: 'Save' }))
  await waitFor(() => expect(screen.getByText('Raw materials')).toBeTruthy())
  const post = fetchMock.mock.calls.find(([url, options]) => url === '/api/catalog/warehouses' && options?.method === 'POST')
  expect(post?.[1]?.headers).toMatchObject({ 'X-CSRF-TOKEN': 'test-csrf' })
})

test('shows a catalog server error', async () => {
  vi.stubGlobal('fetch', vi.fn(async (url: string) => url === '/api/auth/me'
    ? json({ email: 'viewer@example.test', roles: ['Viewer'] }) : json({ title: 'Database unavailable.' }, 503)))
  render(<App />)
  fireEvent.click(await screen.findByRole('button', { name: 'Suppliers' }))
  expect(await screen.findByRole('alert')).toHaveProperty('textContent', 'Database unavailable.')
})

test('shows a validation error returned while saving', async () => {
  vi.stubGlobal('fetch', vi.fn(async (url: string, options?: RequestInit) => {
    if (url === '/api/auth/me') return json({ email: 'admin@example.test', roles: ['Admin'] })
    if (url === '/api/auth/csrf') return json({ token: 'test-csrf' })
    if (url === '/api/catalog/warehouses' && options?.method === 'POST')
      return json({ title: 'Validation failed.', errors: { code: ['Code already exists.'] } }, 400)
    return json({ items: [], total: 0, page: 1, pageSize: 10 })
  }))
  render(<App />)
  fireEvent.click(await screen.findByRole('button', { name: 'Warehouses' }))
  fireEvent.click(await screen.findByRole('button', { name: 'Add Warehouse' }))
  fireEvent.change(screen.getByLabelText('Code'), { target: { value: 'RM' } })
  fireEvent.change(screen.getByLabelText('Name'), { target: { value: 'Raw materials' } })
  fireEvent.click(screen.getByRole('button', { name: 'Save' }))
  expect(await screen.findByRole('alert')).toHaveProperty('textContent', 'Code already exists.')
})

test('viewer can inspect BOM versions without write controls', async () => {
  const bom = { id: 'bom-1', productId: 'product-1', productSku: 'TABLE', code: 'TABLE-BOM', version: 1,
    baseQuantity: 1, baseUnitId: 'unit-1', baseUnitCode: 'PCS', status: 'Released', isDefault: true,
    revision: 2, createdAtUtc: '2026-10-23T00:00:00Z', updatedAtUtc: '2026-10-23T00:00:00Z', lines: [] }
  vi.stubGlobal('fetch', vi.fn(async (url: string) => {
    if (url === '/api/auth/me') return json({ email: 'viewer@example.test', roles: ['Viewer'] })
    if (url.startsWith('/api/catalog/items?')) return json({ items: [{ id: 'product-1', sku: 'TABLE', name: 'Table', kind: 'FinishedProduct', baseUnitId: 'unit-1', baseUnitCode: 'PCS', isActive: true }], total: 1, page: 1, pageSize: 100 })
    if (url === '/api/boms/bom-1') return json(bom)
    if (url.startsWith('/api/boms/?')) return json({ items: [bom], total: 1, page: 1, pageSize: 10 })
    return json({ title: 'Unexpected request' }, 500)
  }))
  render(<App />)
  fireEvent.click(await screen.findByRole('button', { name: 'Bills of Materials' }))
  expect(await screen.findByText('TABLE-BOM')).toBeTruthy()
  expect(screen.queryByRole('button', { name: 'Add BOM' })).toBeNull()
  fireEvent.click(screen.getByRole('button', { name: 'View' }))
  expect(await screen.findByText(/Status:/)).toBeTruthy()
  expect(screen.queryByRole('button', { name: 'Archive' })).toBeNull()
  expect(screen.getByRole('button', { name: 'Calculate materials' })).toBeTruthy()
})

test('admin creates and releases a BOM with CSRF then calculates materials', async () => {
  let status = 'Draft'
  const bom = { id: 'bom-1', productId: 'product-1', productSku: 'TABLE', code: 'TABLE-BOM', version: 1,
    baseQuantity: 1, baseUnitId: 'unit-1', baseUnitCode: 'PCS', isDefault: false, revision: 1,
    createdAtUtc: '2026-10-23T00:00:00Z', updatedAtUtc: '2026-10-23T00:00:00Z',
    lines: [{ id: 'line-1', position: 1, componentItemId: 'raw-1', componentSku: 'WOOD', quantity: 2, unitId: 'unit-2', unitCode: 'KG', childBomId: null }] }
  const fetchMock = vi.fn(async (url: string, options?: RequestInit) => {
    if (url === '/api/auth/me') return json({ email: 'admin@example.test', roles: ['Admin'] })
    if (url === '/api/auth/csrf') return json({ token: 'bom-csrf' })
    if (url.startsWith('/api/catalog/items?')) return json({ items: [
      { id: 'product-1', sku: 'TABLE', name: 'Table', kind: 'FinishedProduct', baseUnitId: 'unit-1', baseUnitCode: 'PCS', isActive: true },
      { id: 'raw-1', sku: 'WOOD', name: 'Wood', kind: 'RawMaterial', baseUnitId: 'unit-2', baseUnitCode: 'KG', isActive: true }], total: 2, page: 1, pageSize: 100 })
    if (url === '/api/boms/' && options?.method === 'POST') return json({ ...bom, status }, 201)
    if (url === '/api/boms/bom-1/release' && options?.method === 'POST') { status = 'Released'; return json({ ...bom, status, revision: 2 }) }
    if (url === '/api/boms/bom-1') return json({ ...bom, status, revision: status === 'Released' ? 2 : 1 })
    if (url.startsWith('/api/boms/bom-1/calculation?')) return json({ tree: { bomId: 'bom-1', productId: 'product-1', productSku: 'TABLE', version: 1, quantity: 3, unitId: 'unit-1', unitCode: 'PCS', lines: [] }, materials: [{ itemId: 'raw-1', sku: 'WOOD', quantity: 6, unitId: 'unit-2', unitCode: 'KG' }] })
    if (url.startsWith('/api/boms/?status=Released')) return json({ items: [], total: 0, page: 1, pageSize: 100 })
    if (url.startsWith('/api/boms/?')) return json({ items: status === 'Released' ? [{ ...bom, status }] : [], total: status === 'Released' ? 1 : 0, page: 1, pageSize: 10 })
    return json({ title: 'Unexpected request' }, 500)
  })
  vi.stubGlobal('fetch', fetchMock)
  render(<App />)
  fireEvent.click(await screen.findByRole('button', { name: 'Bills of Materials' }))
  fireEvent.click(await screen.findByRole('button', { name: 'Add BOM' }))
  fireEvent.change(screen.getAllByLabelText('Product')[1], { target: { value: 'product-1' } })
  fireEvent.change(screen.getByLabelText('Recipe code'), { target: { value: 'TABLE-BOM' } })
  fireEvent.change(screen.getByLabelText('Component 1'), { target: { value: 'raw-1' } })
  fireEvent.change(screen.getByLabelText('Quantity'), { target: { value: '2' } })
  fireEvent.click(screen.getByRole('button', { name: 'Save draft' }))
  expect(await screen.findByRole('button', { name: 'Release' })).toBeTruthy()
  const created = fetchMock.mock.calls.find(([url, options]) => url === '/api/boms/' && options?.method === 'POST')
  expect(created?.[1]?.headers).toMatchObject({ 'X-CSRF-TOKEN': 'bom-csrf' })
  expect(JSON.parse(created?.[1]?.body as string).lines[0]).toMatchObject({ componentItemId: 'raw-1', unitId: 'unit-2', quantity: '2' })
  fireEvent.click(screen.getByRole('button', { name: 'Release' }))
  expect(await screen.findByRole('button', { name: 'Calculate materials' })).toBeTruthy()
  fireEvent.change(screen.getByLabelText('Production quantity'), { target: { value: '3' } })
  fireEvent.click(screen.getByRole('button', { name: 'Calculate materials' }))
  expect(await screen.findByText('WOOD: 6 KG')).toBeTruthy()
})
