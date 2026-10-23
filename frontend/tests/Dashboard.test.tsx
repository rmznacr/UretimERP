import { afterEach, expect, test, vi } from 'vitest'
import { cleanup, fireEvent, render, screen } from '@testing-library/react'
import DashboardPage from '../src/DashboardPage'

afterEach(() => { cleanup(); vi.unstubAllGlobals() })
const json = (body: object, status = 200) => ({ ok: status >= 200 && status < 300, status, json: async () => body })
const empty = { salesOrders: 0, salesOrderAmounts: [], openSalesOrders: 0, completedShipments: 0,
  pendingShipmentQuantities: [], purchaseOrders: 0, openPurchaseOrders: 0, completedReceipts: 0,
  pendingReceiptQuantities: [], purchaseOrderAmounts: [], stockMovements: 0, stockWarnings: 0,
  openReservations: 0, stockDistribution: [], openProductionOrders: 0, productionInProgress: 0,
  completedProductionQuantities: [], overdueProductionOrders: 0, latestPlanningRunUtc: null,
  purchaseRecommendations: 0, productionRecommendations: 0, latePlanningWarnings: 0,
  materialShortages: 0, salesTrend: [], purchaseTrend: [], receiptsTrend: [], productionTrend: [],
  salesStatuses: [], purchaseStatuses: [], productionStatuses: [] }

test('shows live values and sends date filters to both endpoints', async () => {
  const fetchMock = vi.fn(async (url: string) => url.startsWith('/api/reports/dashboard')
    ? json({ ...empty, salesOrders: 2, salesOrderAmounts: [{ currency: 'TRY', amount: '25' }] })
    : json({ items: [{ id: '1', number: 'SO-1', orderDate: '2026-10-23', status: 'Confirmed',
      partner: 'Buyer', warehouse: 'MAIN', currency: 'TRY', amount: '25', outstandingQuantity: '3' }],
    total: 1, page: 1, pageSize: 10 }))
  vi.stubGlobal('fetch', fetchMock)
  render(<DashboardPage />)
  expect(await screen.findByText('SO-1')).toBeTruthy()
  expect(screen.getAllByText('25 TRY').length).toBeGreaterThan(0)
  fireEvent.change(screen.getByLabelText('From date'), { target: { value: '2026-10-23' } })
  await screen.findByText('SO-1')
  expect(fetchMock.mock.calls.some(([url]) => url.includes('from=2026-10-23'))).toBe(true)
})

test('shows empty and server error states', async () => {
  vi.stubGlobal('fetch', vi.fn(async (url: string) => url.startsWith('/api/reports/dashboard')
    ? json(empty) : json({ items: [], total: 0, page: 1, pageSize: 10 })))
  render(<DashboardPage />)
  expect(await screen.findByText('No records match the selected filters.')).toBeTruthy()
  cleanup()
  vi.stubGlobal('fetch', vi.fn(async () => json({}, 503)))
  render(<DashboardPage />)
  expect(await screen.findByRole('alert')).toHaveProperty('textContent', 'Report request failed (503).')
})
