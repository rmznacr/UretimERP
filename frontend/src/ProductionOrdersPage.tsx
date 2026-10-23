import { useEffect, useRef, useState, type FormEvent } from 'react'
import { bomList, catalogList, productionGet, productionList, productionPost,
  type Bom, type CatalogRecord, type CatalogResource, type PageResult, type ProductionOrder, type ProductionStatus } from './api'

type PickerProps = { label: string; resource: CatalogResource | 'boms'; value: string; onChange: (id: string) => void;
  kind?: string; productId?: string; selectedLabel?: string }

export function SearchPicker({ label, resource, value, onChange, kind, productId, selectedLabel }: PickerProps) {
  const [term, setTerm] = useState('')
  const [search, setSearch] = useState('')
  const [page, setPage] = useState(1)
  const [rows, setRows] = useState<(CatalogRecord | Bom)[]>([])
  const [total, setTotal] = useState(0)
  const [error, setError] = useState('')
  const [loading, setLoading] = useState(false)
  useEffect(() => {
    let current = true
    if (resource === 'boms' && !productId) { setRows([]); setTotal(0); return }
    setLoading(true); setError('')
    const query = new URLSearchParams({ page: String(page), pageSize: '20', search })
    if (kind) query.set('kind', kind)
    if (productId) query.set('productId', productId)
    if (resource === 'boms') query.set('status', 'Released')
    const load: Promise<PageResult<CatalogRecord | Bom>> = resource === 'boms' ? bomList(query) : catalogList(resource, query)
    load.then(result => { if (current) { setRows(result.items); setTotal(result.total) } })
      .catch((cause: Error) => { if (current) setError(cause.message) })
      .finally(() => { if (current) setLoading(false) })
    return () => { current = false }
  }, [resource, kind, productId, page, search])
  return <div className="production-picker"><label>{label}<input aria-label={`${label} search`} value={term}
    onChange={event => { setTerm(event.target.value); setPage(1); setSearch(event.target.value.trim()) }} placeholder="Search code or name" /></label>
    {selectedLabel && <p>Selected: <strong>{selectedLabel}</strong></p>}
    {error && <p role="alert" className="error">{error}</p>}
    {loading ? <p role="status">Loading {label.toLowerCase()}…</p> : rows.length === 0 ? <p>No matching {label.toLowerCase()}.</p> :
      <div className="production-options">{rows.map(row => {
        const code = 'sku' in row ? row.sku : 'code' in row ? row.code : ''
        const detail = 'companyName' in row ? row.companyName : 'version' in row ? `v${row.version}` : 'name' in row ? row.name : ''
        return <button key={row.id} type="button" className={value === row.id ? 'selected' : ''}
          onClick={() => onChange(row.id)}>{code} · {detail}</button>
      })}</div>}
    <div className="pagination"><button type="button" disabled={page <= 1} onClick={() => setPage(page - 1)}>Previous</button>
      <span>Page {page} / {Math.max(1, Math.ceil(total / 20))}</span>
      <button type="button" disabled={page * 20 >= total} onClick={() => setPage(page + 1)}>Next</button></div>
  </div>
}

const emptyDraft = () => ({ number: '', productId: '', bomId: '', plannedQuantity: '', sourceWarehouseId: '',
  targetWarehouseId: '', plannedStartUtc: '', plannedEndUtc: '', description: '' })
const utc = (value: string) => value ? new Date(value).toISOString() : null

export default function ProductionOrdersPage({ canWrite }: { canWrite: boolean }) {
  const [rows, setRows] = useState<ProductionOrder[]>([])
  const [total, setTotal] = useState(0)
  const [page, setPage] = useState(1)
  const [search, setSearch] = useState('')
  const [status, setStatus] = useState('')
  const [selected, setSelected] = useState<ProductionOrder | null>(null)
  const [creating, setCreating] = useState(false)
  const [draft, setDraft] = useState(emptyDraft)
  const [productKind, setProductKind] = useState('FinishedProduct')
  const [output, setOutput] = useState('')
  const [loading, setLoading] = useState(true)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState('')
  const [refresh, setRefresh] = useState(0)
  const retryKeys = useRef(new Map<string, string>())

  useEffect(() => {
    let current = true
    setLoading(true); setError('')
    const query = new URLSearchParams({ page: String(page), pageSize: '10' })
    if (search) query.set('search', search)
    if (status) query.set('status', status)
    productionList(query).then(result => { if (current) { setRows(result.items); setTotal(result.total) } })
      .catch((cause: Error) => { if (current) setError(cause.message) })
      .finally(() => { if (current) setLoading(false) })
    return () => { current = false }
  }, [page, search, status, refresh])

  async function post(path: string, body: object) {
    const signature = JSON.stringify({ path, body })
    let key = retryKeys.current.get(signature)
    if (!key) { key = crypto.randomUUID(); retryKeys.current.set(signature, key) }
    const result = await productionPost(path, { ...body, idempotencyKey: key })
    retryKeys.current.delete(signature)
    setSelected(result); setCreating(false); setRefresh(value => value + 1)
    return result
  }

  async function create(event: FormEvent) {
    event.preventDefault(); setError('')
    if (!draft.productId || !draft.bomId || !draft.sourceWarehouseId || !draft.targetWarehouseId) {
      setError('Choose a product, Released BOM and both warehouses.'); return
    }
    setBusy(true)
    try { await post('/', { ...draft, plannedStartUtc: utc(draft.plannedStartUtc), plannedEndUtc: utc(draft.plannedEndUtc) }); setDraft(emptyDraft()) }
    catch (cause) { setError(cause instanceof Error ? cause.message : 'Could not create order.') }
    finally { setBusy(false) }
  }

  async function transition(action: 'release' | 'start' | 'output' | 'cancel') {
    if (!selected) return
    if (!window.confirm(`Confirm ${action} for ${selected.number}?`)) return
    setBusy(true); setError('')
    try { await post(`/${selected.id}/${action}`, action === 'output' ? { quantity: output } : {}); if (action === 'output') setOutput('') }
    catch (cause) { setError(cause instanceof Error ? cause.message : `Could not ${action} order.`) }
    finally { setBusy(false) }
  }

  async function open(id: string) {
    setError('')
    try { setSelected(await productionGet(id)); setCreating(false) }
    catch (cause) { setError(cause instanceof Error ? cause.message : 'Could not load order.') }
  }

  return <section className="catalog-page production-page">
    <div className="catalog-heading"><div><p className="eyebrow">MILESTONE 5 · MANUFACTURING</p><h1>Production Orders</h1>
      <p className="lead">{total} order{total === 1 ? '' : 's'}</p></div>
      {canWrite && <button type="button" className="primary-action" onClick={() => { setCreating(true); setSelected(null); setError('') }}>New order</button>}</div>
    <div className="catalog-filters"><label>Search number<input aria-label="Search orders" value={search} onChange={event => { setSearch(event.target.value); setPage(1) }} /></label>
      <label>Status<select aria-label="Order status" value={status} onChange={event => { setStatus(event.target.value); setPage(1) }}>
        <option value="">All statuses</option>{(['Draft', 'Released', 'InProgress', 'Completed', 'Cancelled'] as ProductionStatus[]).map(value => <option key={value}>{value}</option>)}</select></label></div>
    {error && <p role="alert" className="error">{error}</p>}
    {loading ? <p role="status">Loading production orders…</p> : rows.length === 0 ? <p>No production orders found.</p> :
      <div className="catalog-table-wrap"><table className="catalog-table"><thead><tr><th>Number</th><th>Product</th><th>BOM</th><th>Planned</th><th>Produced</th><th>Status</th><th></th></tr></thead><tbody>
        {rows.map(row => <tr key={row.id}><td>{row.number}</td><td>{row.productSku}</td><td>{row.bomCode} v{row.bomVersion}</td>
          <td>{row.plannedQuantity} {row.productUnitCode}</td><td>{row.producedQuantity}</td><td>{row.status}</td>
          <td><button type="button" onClick={() => void open(row.id)}>View</button></td></tr>)}</tbody></table></div>}
    <div className="catalog-pagination"><span>Page {page} of {Math.max(1, Math.ceil(total / 10))}</span>
      <button type="button" disabled={page <= 1} onClick={() => setPage(page - 1)}>Previous</button>
      <button type="button" disabled={page * 10 >= total} onClick={() => setPage(page + 1)}>Next</button></div>
    {creating && canWrite && <section className="catalog-editor"><div className="catalog-editor-head"><h2>New production order</h2><button onClick={() => setCreating(false)}>Close</button></div>
      <form onSubmit={create}><fieldset disabled={busy}><label>Order number<input required maxLength={50} value={draft.number} onChange={event => setDraft(old => ({ ...old, number: event.target.value }))} /></label>
        <label>Product kind<select value={productKind} onChange={event => { setProductKind(event.target.value); setDraft(old => ({ ...old, productId: '', bomId: '' })) }}><option>FinishedProduct</option><option>SemiFinished</option></select></label>
        <SearchPicker label="Product" resource="items" kind={productKind} value={draft.productId} onChange={id => setDraft(old => ({ ...old, productId: id, bomId: '' }))} />
        <SearchPicker label="Released BOM" resource="boms" productId={draft.productId} value={draft.bomId} onChange={id => setDraft(old => ({ ...old, bomId: id }))} />
        <label>Planned quantity<input required type="number" min="0.000001" step="0.000001" value={draft.plannedQuantity} onChange={event => setDraft(old => ({ ...old, plannedQuantity: event.target.value }))} /></label>
        <SearchPicker label="Source warehouse" resource="warehouses" value={draft.sourceWarehouseId} onChange={id => setDraft(old => ({ ...old, sourceWarehouseId: id }))} />
        <SearchPicker label="Target warehouse" resource="warehouses" value={draft.targetWarehouseId} onChange={id => setDraft(old => ({ ...old, targetWarehouseId: id }))} />
        <label>Planned start<input type="datetime-local" value={draft.plannedStartUtc} onChange={event => setDraft(old => ({ ...old, plannedStartUtc: event.target.value }))} /></label>
        <label>Planned end<input type="datetime-local" value={draft.plannedEndUtc} onChange={event => setDraft(old => ({ ...old, plannedEndUtc: event.target.value }))} /></label>
        <label>Description<input value={draft.description} maxLength={500} onChange={event => setDraft(old => ({ ...old, description: event.target.value }))} /></label>
        <button type="submit" className="primary-action" disabled={busy}>{busy ? 'Creating…' : 'Create draft'}</button></fieldset></form></section>}
    {selected && <section className="catalog-editor"><div className="catalog-editor-head"><h2>{selected.number}</h2><button onClick={() => setSelected(null)}>Close</button></div>
      <p><strong>{selected.status}</strong> · {selected.productSku} · BOM {selected.bomCode} v{selected.bomVersion}</p>
      <p>Planned {selected.plannedQuantity}, produced {selected.producedQuantity}, remaining {selected.remainingQuantity} {selected.productUnitCode}.</p>
      <p>Source {selected.sourceWarehouseCode} → target {selected.targetWarehouseCode}.</p>
      <p>Planned {selected.plannedStartUtc ? new Date(selected.plannedStartUtc).toLocaleString() : '—'} to {selected.plannedEndUtc ? new Date(selected.plannedEndUtc).toLocaleString() : '—'}.</p>
      <p>Actual {selected.actualStartUtc ? new Date(selected.actualStartUtc).toLocaleString() : '—'} to {selected.actualEndUtc ? new Date(selected.actualEndUtc).toLocaleString() : '—'}.</p>
      {selected.description && <p>{selected.description}</p>}
      <h3>Material snapshot</h3><ul>{selected.materials.map(material => <li key={material.position}>{material.sku}: {material.quantityPerBom} {material.unitCode} per BOM base quantity</li>)}</ul>
      <h3>Material availability</h3><table><thead><tr><th>Material</th><th>Required</th><th>Available</th><th>Status</th></tr></thead><tbody>
        {selected.requirements.map(required => <tr key={required.itemId}><td>{required.sku}</td><td>{required.requiredQuantity} {required.unitCode}</td>
          <td>{required.availableQuantity}</td><td>{selected.status === 'Completed' ? 'Consumed' : selected.status === 'Cancelled' ? 'Released' : required.sufficient ? required.reservationId ? 'Reserved' : 'Sufficient' : 'Insufficient'}</td></tr>)}</tbody></table>
      {canWrite && <div className="bom-actions">
        {selected.status === 'Draft' && <button disabled={busy || selected.requirements.some(item => !item.sufficient)} onClick={() => void transition('release')}>Release and reserve</button>}
        {selected.status === 'Released' && <button disabled={busy} onClick={() => void transition('start')}>Start production</button>}
        {selected.status === 'InProgress' && <label>Produced quantity<input aria-label="Produced quantity" type="number" min="0.000001" max={selected.remainingQuantity} step="0.000001" value={output} onChange={event => setOutput(event.target.value)} /></label>}
        {selected.status === 'InProgress' && <button disabled={busy || !output || Number(output) <= 0 || Number(output) > Number(selected.remainingQuantity)} onClick={() => void transition('output')}>Record output</button>}
        {(['Draft', 'Released', 'InProgress'] as ProductionStatus[]).includes(selected.status) && Number(selected.producedQuantity) === 0 &&
          <button disabled={busy} onClick={() => void transition('cancel')}>Cancel order</button>}
      </div>}
      <h3>Activity</h3>{selected.events.length === 0 ? <p>No events yet.</p> : <table><thead><tr><th>Time</th><th>Action</th><th>Output</th><th>Stock operations</th></tr></thead><tbody>
        {selected.events.map(event => <tr key={event.id}><td>{new Date(event.occurredAtUtc).toLocaleString()}</td><td>{event.kind}</td>
          <td>{event.outputQuantity ?? '—'}</td><td>{event.inventoryOperationIds.length}</td></tr>)}</tbody></table>}
    </section>}
  </section>
}
