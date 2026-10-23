import { useEffect, useState } from 'react'

type Money = { currency: string; amount: string }
type Quantity = { unit: string; quantity: string }
type Point = { date: string; value: number }
type QuantityPoint = Point & { unit: string }
type StatusPoint = { status: string; count: number }
type StockSlice = { sku: string; warehouse: string; unit: string; onHand: string; reserved: string; available: string }
type Dashboard = {
  salesOrders: number; salesOrderAmounts: Money[]; openSalesOrders: number; completedShipments: number;
  pendingShipmentQuantities: Quantity[]; purchaseOrders: number; openPurchaseOrders: number;
  completedReceipts: number; pendingReceiptQuantities: Quantity[]; purchaseOrderAmounts: Money[]; stockMovements: number;
  stockWarnings: number; openReservations: number; stockDistribution: StockSlice[]; openProductionOrders: number;
  productionInProgress: number; completedProductionQuantities: Quantity[]; overdueProductionOrders: number;
  latestPlanningRunUtc: string | null; purchaseRecommendations: number; productionRecommendations: number;
  latePlanningWarnings: number; materialShortages: number; salesTrend: Point[]; purchaseTrend: Point[];
  receiptsTrend: Point[]; productionTrend: QuantityPoint[]; salesStatuses: StatusPoint[];
  purchaseStatuses: StatusPoint[]; productionStatuses: StatusPoint[];
}
type OrderRow = { id: string; number: string; orderDate: string; status: string; partner: string;
  warehouse: string; currency: string; amount: string; outstandingQuantity: string }
type BalanceRow = { itemId: string; warehouseId: string; onHand: string; reserved: string; available: string }
type MovementRow = { id: string; occurredAtUtc: string; itemId: string; warehouseId: string; kind: string; quantityDelta: string; sourceReference: string | null }
type ProductionRow = { id: string; number: string; createdAtUtc: string; status: string; productId: string; warehouseId: string; unit: string; planned: string; produced: string }
type RecommendationRow = { id: string; needDate: string; kind: string; itemId: string; warehouseId: string; sku: string; unit: string; quantity: string; releaseDate: string }
type Page<T> = { items: T[]; total: number; page: number; pageSize: number }
type ReportRow = OrderRow | BalanceRow | MovementRow | ProductionRow | RecommendationRow
type Kind = 'sales' | 'purchases' | 'balances' | 'movements' | 'production' | 'recommendations'

async function read<T>(path: string): Promise<T> {
  const response = await fetch(path, { credentials: 'same-origin' })
  if (!response.ok) throw new Error(response.status === 403 ? 'Access denied.' : 'Report request failed (' + response.status + ').')
  return response.json() as Promise<T>
}
function Bars({ title, values }: { title: string; values: { label: string; value: number }[] }) {
  const max = Math.max(1, ...values.map(x => x.value))
  return <section className="report-chart"><h3>{title}</h3>{values.length === 0
    ? <p className="muted">No data for the selected period.</p>
    : <div className="report-bars">{values.slice(-12).map((x, i) =>
      <div className="report-bar" key={x.label + i} title={x.label + ': ' + x.value}>
        <span>{x.value}</span><div style={{ height: Math.max(3, x.value / max * 100) + '%' }} />
        <small>{x.label}</small>
      </div>)}</div>}</section>
}
export default function DashboardPage() {
  const [from, setFrom] = useState('')
  const [to, setTo] = useState('')
  const [kind, setKind] = useState<Kind>('sales')
  const [warehouseId, setWarehouseId] = useState('')
  const [itemId, setItemId] = useState('')
  const [status, setStatus] = useState('')
  const [sort, setSort] = useState('date')
  const [descending, setDescending] = useState(true)
  const [page, setPage] = useState(1)
  const [dashboard, setDashboard] = useState<Dashboard | null>(null)
  const [rows, setRows] = useState<Page<ReportRow> | null>(null)
  const [loading, setLoading] = useState(true)
  const [error, setError] = useState('')
  const [exporting, setExporting] = useState(false)
  const query = new URLSearchParams()
  if (from) query.set('from', from)
  if (to) query.set('to', to)
  if (warehouseId) query.set('warehouseId', warehouseId)
  if (itemId) query.set('itemId', itemId)
  const queryString = query.toString()
  const reportQuery = new URLSearchParams(query)
  if (status) reportQuery.set('status', status)
  reportQuery.set('sort', sort)
  reportQuery.set('descending', String(descending))
  const reportQueryString = reportQuery.toString()
  useEffect(() => {
    let active = true
    setLoading(true)
    setError('')
    Promise.all([
      read<Dashboard>('/api/reports/dashboard?' + queryString),
      read<Page<ReportRow>>('/api/reports/' + kind + '?' + reportQueryString + '&page=' + page + '&pageSize=10'),
    ]).then(([d, r]) => {
      if (!Array.isArray(d.salesOrderAmounts) || !Array.isArray(d.stockDistribution) || !Array.isArray(r.items))
        throw new Error('Invalid report response.')
      if (active) { setDashboard(d); setRows(r) }
    })
      .catch((e: Error) => { if (active) setError(e.message) })
      .finally(() => { if (active) setLoading(false) })
    return () => { active = false }
  }, [queryString, reportQueryString, kind, page])
  async function exportCsv() {
    setExporting(true)
    setError('')
    try {
      const response = await fetch('/api/reports/' + kind + '/csv?' + reportQueryString, { credentials: 'same-origin' })
      if (!response.ok) throw new Error('CSV export failed (' + response.status + ').')
      const blob = await response.blob()
      const url = URL.createObjectURL(blob)
      const link = document.createElement('a')
      link.href = url
      link.download = 'uretimerp-' + kind + '-' + new Date().toISOString().slice(0, 10) + '.csv'
      document.body.append(link)
      link.click()
      link.remove()
      URL.revokeObjectURL(url)
    } catch (e) { setError(e instanceof Error ? e.message : 'CSV export failed.') }
    finally { setExporting(false) }
  }
  return <div className="dashboard-page">
    <p className="eyebrow">LIVE REPORTING</p><h1>Overview</h1>
    <p className="lead">Orders, stock and planning from PostgreSQL. Amounts represent orders, not revenue or expense.</p>
    <div className="report-filters">
      <label>From<input aria-label="From date" type="date" value={from} onChange={e => { setFrom(e.target.value); setPage(1) }} /></label>
      <label>To<input aria-label="To date" type="date" value={to} onChange={e => { setTo(e.target.value); setPage(1) }} /></label>
      <label>Warehouse ID<input aria-label="Warehouse ID" value={warehouseId} onChange={e => { setWarehouseId(e.target.value); setPage(1) }} /></label>
      <label>Item ID<input aria-label="Item ID" value={itemId} onChange={e => { setItemId(e.target.value); setPage(1) }} /></label>
    </div>
    {loading && <p role="status">Loading reports…</p>}
    {error && <p role="alert" className="error">{error}</p>}
    {dashboard && !loading && <>
      <div className="report-kpis">
        <section><h2>Sales</h2><strong>{dashboard.salesOrders}</strong><span>orders · {dashboard.openSalesOrders} open</span><p>{dashboard.salesOrderAmounts.length
          ? dashboard.salesOrderAmounts.map(x => x.amount + ' ' + x.currency).join(' · ') : 'No order amounts'}</p>
          <small>{dashboard.completedShipments} shipments · {dashboard.pendingShipmentQuantities.map(x => x.quantity + ' ' + x.unit).join(' · ') || 'none'} pending</small></section>
        <section><h2>Purchasing</h2><strong>{dashboard.purchaseOrders}</strong><span>orders · {dashboard.openPurchaseOrders} open</span>
          <p>{dashboard.purchaseOrderAmounts.length ? dashboard.purchaseOrderAmounts.map(x => x.amount + ' ' + x.currency).join(' · ') : 'No order amounts'}</p>
          <small>{dashboard.completedReceipts} receipts · {dashboard.pendingReceiptQuantities.map(x => x.quantity + ' ' + x.unit).join(' · ') || 'none'} pending</small></section>
        <section><h2>Inventory</h2><strong>{dashboard.stockMovements}</strong><span>stock movements</span>
          <p>{dashboard.openReservations} active reservations</p><small>{dashboard.stockWarnings} balance warnings</small></section>
        <section><h2>Production</h2><strong>{dashboard.openProductionOrders}</strong><span>open orders · {dashboard.productionInProgress} in progress</span>
          <p>{dashboard.completedProductionQuantities.map(x => x.quantity + ' ' + x.unit).join(' · ') || 'No completed quantity'}</p><small>{dashboard.overdueProductionOrders} overdue</small></section>
        <section><h2>MRP</h2><strong>{dashboard.purchaseRecommendations + dashboard.productionRecommendations}</strong>
          <span>latest-run recommendations</span><p>{dashboard.purchaseRecommendations} buy · {dashboard.productionRecommendations} make</p>
          <small>{dashboard.latestPlanningRunUtc ? new Date(dashboard.latestPlanningRunUtc).toLocaleString() : 'No saved plan'} · {dashboard.latePlanningWarnings} late · {dashboard.materialShortages} shortages</small></section>
      </div>
      <div className="report-charts">
        <Bars title="Sales order trend" values={dashboard.salesTrend.map(x => ({ label: x.date, value: x.value }))} />
        <Bars title="Production quantity" values={dashboard.productionTrend.map(x => ({ label: x.date + ' ' + x.unit, value: x.value }))} />
        <Bars title="Purchase order trend" values={dashboard.purchaseTrend.map(x => ({ label: x.date, value: x.value }))} />
        <Bars title="Goods receipts" values={dashboard.receiptsTrend.map(x => ({ label: x.date, value: x.value }))} />
        <Bars title="MRP proposals" values={[{ label: 'Buy', value: dashboard.purchaseRecommendations }, { label: 'Make', value: dashboard.productionRecommendations }]} />
        <Bars title="Stock distribution (on hand)" values={dashboard.stockDistribution.map(x => ({ label: x.sku + ' / ' + x.warehouse + ' (' + x.unit + ')', value: Number(x.onHand) }))} />
        <Bars title="Order status distribution" values={[...dashboard.salesStatuses.map(x => ({ label: 'S: ' + x.status, value: x.count })),
          ...dashboard.purchaseStatuses.map(x => ({ label: 'P: ' + x.status, value: x.count })),
          ...dashboard.productionStatuses.map(x => ({ label: 'WO: ' + x.status, value: x.count }))]} />
      </div>
    </>}
    <section className="report-table-section">
      <div className="report-table-heading"><h2>Detailed reports</h2><button onClick={exportCsv} disabled={exporting || loading}>{exporting ? 'Exporting…' : 'Export CSV'}</button></div>
      <div className="report-filters"><label>Report<select aria-label="Report type" value={kind} onChange={e => { setKind(e.target.value as Kind); setPage(1) }}>
        <option value="sales">Sales orders</option><option value="purchases">Purchase orders</option><option value="balances">Stock balances</option>
        <option value="movements">Stock movements</option><option value="production">Production orders</option><option value="recommendations">Latest MRP recommendations</option>
      </select></label>
      <label>Status / kind<input aria-label="Status or kind" value={status} onChange={e => { setStatus(e.target.value); setPage(1) }} placeholder="Optional" /></label>
      <label>Sort<select aria-label="Sort" value={sort} onChange={e => { setSort(e.target.value); setPage(1) }}>
        <option value="date">Date</option><option value="number">Number</option><option value="amount">Amount</option><option value="status">Status</option>
      </select></label>
      <label>Direction<select aria-label="Direction" value={descending ? 'desc' : 'asc'} onChange={e => { setDescending(e.target.value === 'desc'); setPage(1) }}>
        <option value="desc">Descending</option><option value="asc">Ascending</option>
      </select></label></div>
      {!loading && rows && (rows.total === 0 ? <p className="catalog-empty">No records match the selected filters.</p>
        : <div className="catalog-table-wrap"><table><thead><tr>{kind === 'balances'
          ? <><th>Item</th><th>Warehouse</th><th>On hand</th><th>Reserved</th><th>Available</th></>
          : kind === 'movements' ? <><th>Date</th><th>Item</th><th>Warehouse</th><th>Kind</th><th>Delta</th><th>Source</th></>
          : kind === 'production' ? <><th>Number</th><th>Date</th><th>Status</th><th>Product</th><th>Warehouse</th><th>Planned</th><th>Produced</th></>
          : kind === 'recommendations' ? <><th>Need</th><th>Kind</th><th>SKU</th><th>Warehouse</th><th>Quantity</th><th>Release</th></>
          : <><th>Number</th><th>Date</th><th>Status</th><th>Partner</th><th>Warehouse</th><th>Order amount</th><th>Pending units</th></>}</tr></thead>
          <tbody>{rows.items.map(row => kind === 'balances' && 'onHand' in row
            ? <tr key={row.itemId + row.warehouseId}><td>{row.itemId}</td><td>{row.warehouseId}</td><td>{row.onHand}</td><td>{row.reserved}</td><td>{row.available}</td></tr>
            : kind === 'movements' && 'quantityDelta' in row
              ? <tr key={row.id}><td>{row.occurredAtUtc}</td><td>{row.itemId}</td><td>{row.warehouseId}</td><td>{row.kind}</td><td>{row.quantityDelta}</td><td>{row.sourceReference}</td></tr>
              : kind === 'production' && 'planned' in row
                ? <tr key={row.id}><td>{row.number}</td><td>{row.createdAtUtc}</td><td>{row.status}</td><td>{row.productId}</td><td>{row.warehouseId}</td><td>{row.planned} {row.unit}</td><td>{row.produced} {row.unit}</td></tr>
                : kind === 'recommendations' && 'releaseDate' in row
                  ? <tr key={row.id}><td>{row.needDate}</td><td>{row.kind}</td><td>{row.sku}</td><td>{row.warehouseId}</td><td>{row.quantity} {row.unit}</td><td>{row.releaseDate}</td></tr>
                  : 'partner' in row ? <tr key={row.id}><td>{row.number}</td><td>{row.orderDate}</td><td>{row.status}</td><td>{row.partner}</td><td>{row.warehouse}</td><td>{row.amount} {row.currency}</td><td>{row.outstandingQuantity}</td></tr> : null)}</tbody></table></div>)}
      {rows && rows.total > 0 && <div className="pagination"><button disabled={page === 1} onClick={() => setPage(page - 1)}>Previous</button>
        <span>Page {page} · {rows.total} records</span><button disabled={page * 10 >= rows.total} onClick={() => setPage(page + 1)}>Next</button></div>}
    </section>
  </div>
}
