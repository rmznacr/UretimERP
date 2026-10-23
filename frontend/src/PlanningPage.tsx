import { useEffect, useState, type FormEvent } from 'react'
import { catalogList, planningGet, planningList, planningWrite, type CatalogRecord, type PlanningBucket,
  type PlanningPolicy, type PlanningRecommendation, type PlanningRun, type PlanningWarning } from './api'

const today = () => new Date().toISOString().slice(0, 10)
const plusDays = (value: string, days: number) => {
  const date = new Date(`${value}T12:00:00Z`)
  date.setUTCDate(date.getUTCDate() + days)
  return date.toISOString().slice(0, 10)
}
type Tab = 'needs' | 'projection' | 'purchase' | 'production' | 'warnings'
const tabs: { key: Tab; label: string }[] = [
  { key: 'needs', label: 'Material needs' }, { key: 'projection', label: 'Stock projection' },
  { key: 'purchase', label: 'Purchase proposals' }, { key: 'production', label: 'Production proposals' },
  { key: 'warnings', label: 'Warnings' },
]

export default function PlanningPage({ canWrite }: { canWrite: boolean }) {
  const [runs, setRuns] = useState<PlanningRun[]>([])
  const [historyPage, setHistoryPage] = useState(1)
  const [historyTotal, setHistoryTotal] = useState(0)
  const [selected, setSelected] = useState<PlanningRun | null>(null)
  const [tab, setTab] = useState<Tab>('needs')
  const [resultPage, setResultPage] = useState(1)
  const [resultTotal, setResultTotal] = useState(0)
  const [buckets, setBuckets] = useState<PlanningBucket[]>([])
  const [recommendations, setRecommendations] = useState<PlanningRecommendation[]>([])
  const [warnings, setWarnings] = useState<PlanningWarning[]>([])
  const [startDate, setStartDate] = useState(today)
  const [endDate, setEndDate] = useState(() => plusDays(today(), 30))
  const [itemSearch, setItemSearch] = useState('')
  const [items, setItems] = useState<CatalogRecord[]>([])
  const [itemId, setItemId] = useState('')
  const [warehouseId, setWarehouseId] = useState('')
  const [warehouses, setWarehouses] = useState<CatalogRecord[]>([])
  const [policy, setPolicy] = useState<PlanningPolicy | null>(null)
  const [purchaseDays, setPurchaseDays] = useState('')
  const [productionDays, setProductionDays] = useState('')
  const [supplierId, setSupplierId] = useState('')
  const [suppliers, setSuppliers] = useState<CatalogRecord[]>([])
  const [loading, setLoading] = useState(true)
  const [resultLoading, setResultLoading] = useState(false)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState('')
  const [refresh, setRefresh] = useState(0)

  useEffect(() => {
    let live = true
    setLoading(true)
    planningList<PlanningRun>('/runs', new URLSearchParams({ page: String(historyPage), pageSize: '10' }))
      .then(page => { if (live) { setRuns(page.items); setHistoryTotal(page.total) } })
      .catch((cause: Error) => { if (live) setError(cause.message) })
      .finally(() => { if (live) setLoading(false) })
    return () => { live = false }
  }, [historyPage, refresh])

  useEffect(() => {
    let live = true
    catalogList('items', new URLSearchParams({ search: itemSearch, active: 'true', pageSize: '20' }))
      .then(page => { if (live) setItems(page.items) }).catch((cause: Error) => { if (live) setError(cause.message) })
    return () => { live = false }
  }, [itemSearch])
  useEffect(() => {
    catalogList('warehouses', new URLSearchParams({ active: 'true', pageSize: '100' }))
      .then(page => setWarehouses(page.items)).catch((cause: Error) => setError(cause.message))
    catalogList('suppliers', new URLSearchParams({ active: 'true', pageSize: '100' }))
      .then(page => setSuppliers(page.items)).catch((cause: Error) => setError(cause.message))
  }, [])
  useEffect(() => {
    if (!itemId) { setPolicy(null); return }
    let live = true
    planningGet<PlanningPolicy>(`/policies/${itemId}`).then(value => {
      if (live) { setPolicy(value); setPurchaseDays(value.purchaseLeadDays?.toString() ?? '');
        setProductionDays(value.productionLeadDays?.toString() ?? ''); setSupplierId(value.preferredSupplierId ?? '') }
    }).catch((cause: Error) => { if (live) setError(cause.message) })
    return () => { live = false }
  }, [itemId])
  useEffect(() => {
    if (!selected) return
    let live = true
    setResultLoading(true)
    const query = new URLSearchParams({ page: String(resultPage), pageSize: '20' })
    if (itemId) query.set('itemId', itemId)
    if (warehouseId && tab !== 'purchase' && tab !== 'production' && tab !== 'warnings') query.set('warehouseId', warehouseId)
    const path = `/runs/${selected.id}`
    const work = tab === 'needs' || tab === 'projection'
      ? planningList<PlanningBucket>(`${path}/buckets`, query).then(page => {
        if (live) { setBuckets(page.items); setResultTotal(page.total) }
      })
      : tab === 'warnings'
        ? planningList<PlanningWarning>(`${path}/warnings`, new URLSearchParams({ page: String(resultPage), pageSize: '20' }))
          .then(page => { if (live) { setWarnings(page.items); setResultTotal(page.total) } })
        : planningList<PlanningRecommendation>(`${path}/recommendations`, new URLSearchParams({
            page: String(resultPage), pageSize: '20', kind: tab === 'purchase' ? 'Purchase' : 'Production',
            ...(itemId ? { itemId } : {}),
          })).then(page => { if (live) { setRecommendations(page.items); setResultTotal(page.total) } })
    work.catch((cause: Error) => { if (live) setError(cause.message) })
      .finally(() => { if (live) setResultLoading(false) })
    return () => { live = false }
  }, [selected, tab, resultPage, itemId, warehouseId])

  async function run(event: FormEvent) {
    event.preventDefault(); setError('')
    if (endDate < startDate) { setError('End date must follow start date.'); return }
    setBusy(true)
    try {
      const value = await planningWrite<PlanningRun>('/runs', { startDate, endDate, poolWarehouses: false }, 'POST')
      setSelected(value); setTab('needs'); setResultPage(1); setHistoryPage(1); setRefresh(n => n + 1)
    } catch (cause) { setError(cause instanceof Error ? cause.message : 'Could not run planning.') }
    finally { setBusy(false) }
  }
  async function savePolicy(event: FormEvent) {
    event.preventDefault(); setError('')
    if (!itemId) { setError('Choose an item.'); return }
    setBusy(true)
    try {
      const value = await planningWrite<PlanningPolicy>(`/policies/${itemId}`, {
        purchaseLeadDays: purchaseDays === '' ? null : Number(purchaseDays),
        productionLeadDays: productionDays === '' ? null : Number(productionDays),
        preferredSupplierId: supplierId || null,
      }, 'PUT')
      setPolicy(value)
    } catch (cause) { setError(cause instanceof Error ? cause.message : 'Could not save policy.') }
    finally { setBusy(false) }
  }
  const chooseTab = (value: Tab) => { setTab(value); setResultPage(1) }
  return <section className="catalog-page"><div className="catalog-heading"><div><p className="eyebrow">MILESTONE 7 · PLANNING</p>
    <h1>Material Requirements Planning</h1><p className="lead">Daily, warehouse specific plans. Recommendations do not create orders.</p></div></div>
    {error && <p role="alert" className="error">{error}</p>}
    {canWrite && <div className="catalog-form"><h2>Run planning</h2><form onSubmit={run}>
      <label>Start date<input type="date" aria-label="Planning start" required value={startDate} onChange={e => setStartDate(e.target.value)} /></label>
      <label>End date<input type="date" aria-label="Planning end" required value={endDate} onChange={e => setEndDate(e.target.value)} /></label>
      <p>Warehouses are planned separately. Lead times use calendar days.</p>
      <button className="primary-action" disabled={busy}>Run MRP</button></form></div>}
    <div className="catalog-filters"><label>Search item<input aria-label="Search planning item" value={itemSearch} onChange={e => setItemSearch(e.target.value)} /></label>
      <label>Item<select aria-label="Planning item" value={itemId} onChange={e => { setItemId(e.target.value); setResultPage(1) }}>
        <option value="">All items</option>{items.map(item => <option key={item.id} value={item.id}>{item.sku}</option>)}
      </select></label><label>Warehouse<select aria-label="Planning warehouse" value={warehouseId} onChange={e => { setWarehouseId(e.target.value); setResultPage(1) }}>
        <option value="">All warehouses</option>{warehouses.map(value => <option key={value.id} value={value.id}>{value.code}</option>)}
      </select></label></div>
    {canWrite && itemId && <div className="catalog-form"><h2>Item lead time policy</h2><form onSubmit={savePolicy}>
      <label>Purchase lead days<input type="number" min="0" max="365" value={purchaseDays} onChange={e => setPurchaseDays(e.target.value)} /></label>
      <label>Production lead days<input type="number" min="0" max="365" value={productionDays} onChange={e => setProductionDays(e.target.value)} /></label>
      <label>Preferred supplier<select value={supplierId} onChange={e => setSupplierId(e.target.value)}><option value="">No preference</option>
        {suppliers.map(value => <option key={value.id} value={value.id}>{value.code}</option>)}</select></label>
      <button disabled={busy}>Save policy</button>{policy && <span>Last saved: {policy.updatedAtUtc.slice(0, 10)}</span>}</form></div>}
    <h2>Planning history</h2>{loading ? <p role="status">Loading plans…</p> : runs.length === 0 ? <p>No planning runs yet.</p>
      : <div className="catalog-table-wrap"><table className="catalog-table"><thead><tr><th>Created</th><th>Horizon</th><th>Version</th><th>Needs</th><th>Proposals</th><th>Warnings</th><th></th></tr></thead><tbody>
        {runs.map(value => <tr key={value.id}><td>{value.createdAtUtc.slice(0, 16).replace('T', ' ')}</td><td>{value.startDate} – {value.endDate}</td>
          <td>{value.algorithmVersion}</td><td>{value.bucketCount}</td><td>{value.recommendationCount}</td><td>{value.warningCount}</td>
          <td><button onClick={() => { setSelected(value); setResultPage(1) }}>View</button></td></tr>)}</tbody></table></div>}
    <div className="catalog-pagination"><span>Page {historyPage} of {Math.max(1, Math.ceil(historyTotal / 10))}</span>
      <button disabled={historyPage <= 1} onClick={() => setHistoryPage(n => n - 1)}>Previous</button>
      <button disabled={historyPage * 10 >= historyTotal} onClick={() => setHistoryPage(n => n + 1)}>Next</button></div>
    {selected && <section><h2>Plan {selected.createdAtUtc.slice(0, 16).replace('T', ' ')}</h2>
      <p>Source SHA-256: <code>{selected.sourceHash}</code></p>
      <div className="catalog-filters" role="tablist" aria-label="Planning results">{tabs.map(value => <button role="tab" aria-selected={tab === value.key}
        key={value.key} onClick={() => chooseTab(value.key)}>{value.label}</button>)}</div>
      {resultLoading ? <p role="status">Loading results…</p> : resultTotal === 0 ? <p>No results for this filter.</p>
        : tab === 'warnings' ? <div className="catalog-table-wrap"><table className="catalog-table"><thead><tr><th>Code</th><th>Date</th><th>Message</th></tr></thead><tbody>
          {warnings.map((value, index) => <tr key={`${value.code}-${index}`}><td>{value.code}</td><td>{value.date ?? '—'}</td><td>{value.message}</td></tr>)}</tbody></table></div>
          : tab === 'purchase' || tab === 'production' ? <div className="catalog-table-wrap"><table className="catalog-table"><thead><tr><th>Item</th><th>Warehouse</th><th>Quantity</th><th>Need</th><th>Release</th><th>Source</th><th>Demand path</th></tr></thead><tbody>
            {recommendations.map(value => <tr key={value.id}><td>{value.sku}</td><td>{value.warehouseCode}</td><td>{value.quantity} {value.unitCode}</td>
              <td>{value.needDate}</td><td>{value.releaseDate}</td><td>{value.kind === 'Purchase' ? value.supplierCode ?? 'Unassigned' : `${value.bomCode} v${value.bomVersion}`}</td>
              <td>{value.pegging.map((peg, index) => <div key={index}>{peg.path} · {peg.quantity} ({peg.reference})</div>)}</td></tr>)}</tbody></table></div>
            : <div className="catalog-table-wrap"><table className="catalog-table"><thead><tr><th>Date</th><th>Item</th><th>Warehouse</th>
              {tab === 'needs' ? <><th>Gross</th><th>Reserved coverage</th><th>Net</th><th>Planned receipt</th></>
                : <><th>Opening available</th><th>Scheduled receipt</th><th>Planned release</th><th>Projected available</th></>}</tr></thead><tbody>
              {buckets.map((value, index) => <tr key={`${value.itemId}-${value.warehouseId}-${value.date}-${index}`}><td>{value.date}</td><td>{value.sku}</td><td>{value.warehouseCode}</td>
                {tab === 'needs' ? <><td>{value.grossRequirements}</td><td>{value.coveredByReservations}</td><td>{value.netRequirements}</td><td>{value.plannedOrderReceipts}</td></>
                  : <><td>{value.availableInventory}</td><td>{value.scheduledReceipts}</td><td>{value.plannedOrderReleases}</td><td>{value.projectedAvailable}</td></>}</tr>)}</tbody></table></div>}
      <div className="catalog-pagination"><span>Page {resultPage} of {Math.max(1, Math.ceil(resultTotal / 20))}</span>
        <button disabled={resultPage <= 1} onClick={() => setResultPage(n => n - 1)}>Previous</button>
        <button disabled={resultPage * 20 >= resultTotal} onClick={() => setResultPage(n => n + 1)}>Next</button></div>
    </section>}
  </section>
}
