import { useEffect, useRef, useState, type FormEvent } from 'react'
import { catalogGet, customerList, salesGet, salesList, salesPost, type Customer, type SalesOrder, type SalesStatus } from './api'
import { SearchPicker } from './ProductionOrdersPage'

type LineDraft = { itemId: string; sku: string; unitId: string; unitCode: string; quantity: string; unitPrice: string }
const blankLine = (): LineDraft => ({ itemId: '', sku: '', unitId: '', unitCode: '', quantity: '1', unitPrice: '0' })
const blank = () => ({ number: '', customerId: '', warehouseId: '', orderDate: new Date().toISOString().slice(0, 10),
  expectedDate: '', currency: 'TRY', description: '', lines: [blankLine()] })

function CustomerPicker({ value, onChange }: { value: string; onChange: (id: string) => void }) {
  const [search, setSearch] = useState('')
  const [rows, setRows] = useState<Customer[]>([])
  const [error, setError] = useState('')
  useEffect(() => {
    let current = true
    const query = new URLSearchParams({ search, active: 'true', pageSize: '10' })
    customerList(query).then(result => { if (current) setRows(result.items) })
      .catch((cause: Error) => { if (current) setError(cause.message) })
    return () => { current = false }
  }, [search])
  return <label>Customer<input aria-label="Search customer" placeholder="Search code or company" value={search} onChange={e => setSearch(e.target.value)} />
    <select aria-label="Choose customer" required value={value} onChange={e => onChange(e.target.value)}><option value="">Choose customer</option>
      {rows.map(row => <option key={row.id} value={row.id}>{row.code} · {row.companyName}</option>)}
      {value && !rows.some(row => row.id === value) && <option value={value}>Selected customer</option>}</select>{error && <span role="alert">{error}</span>}</label>
}

export default function SalesOrdersPage({ canWrite }: { canWrite: boolean }) {
  const [rows, setRows] = useState<SalesOrder[]>([])
  const [total, setTotal] = useState(0)
  const [page, setPage] = useState(1)
  const [search, setSearch] = useState('')
  const [status, setStatus] = useState('')
  const [selected, setSelected] = useState<SalesOrder | null>(null)
  const [creating, setCreating] = useState(false)
  const [draft, setDraft] = useState(blank)
  const [allocations, setAllocations] = useState<Record<string, string>>({})
  const [shipments, setShipments] = useState<Record<string, string>>({})
  const [shipmentReference, setShipmentReference] = useState('')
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
    salesList(query).then(result => { if (current) { setRows(result.items); setTotal(result.total) } })
      .catch((cause: Error) => { if (current) setError(cause.message) })
      .finally(() => { if (current) setLoading(false) })
    return () => { current = false }
  }, [page, search, status, refresh])

  function changeLine(index: number, values: Partial<LineDraft>) {
    setDraft(old => ({ ...old, lines: old.lines.map((line, i) => i === index ? { ...line, ...values } : line) }))
  }
  async function chooseItem(index: number, id: string) {
    try {
      const item = await catalogGet('items', id)
      changeLine(index, { itemId: id, sku: item.sku ?? '', unitId: item.baseUnitId ?? '', unitCode: item.baseUnitCode ?? '' })
    } catch (cause) { setError(cause instanceof Error ? cause.message : 'Could not load item.') }
  }
  async function post(path: string, body: object) {
    const signature = JSON.stringify({ path, body })
    let key = retryKeys.current.get(signature)
    if (!key) { key = crypto.randomUUID(); retryKeys.current.set(signature, key) }
    const result = await salesPost(path, { ...body, idempotencyKey: key })
    retryKeys.current.delete(signature)
    setSelected(result); setCreating(false); setRefresh(value => value + 1)
    return result
  }
  async function create(event: FormEvent) {
    event.preventDefault(); setError('')
    if (!draft.customerId || !draft.warehouseId || draft.lines.some(line => !line.itemId || !line.unitId)) {
      setError('Choose a customer, warehouse and item for every line.'); return
    }
    setBusy(true)
    try {
      await post('/', { ...draft, expectedDate: draft.expectedDate || null,
        lines: draft.lines.map(line => ({ itemId: line.itemId, unitId: line.unitId, quantity: line.quantity, unitPrice: line.unitPrice })) })
      setDraft(blank())
    } catch (cause) { setError(cause instanceof Error ? cause.message : 'Could not create sales order.') }
    finally { setBusy(false) }
  }
  async function open(id: string) {
    setError('')
    try { setSelected(await salesGet(id)); setCreating(false) }
    catch (cause) { setError(cause instanceof Error ? cause.message : 'Could not load sales order.') }
  }
  async function transition(action: 'confirm' | 'cancel' | 'allocate' | 'ship', lineId?: string) {
    if (!selected) return
    const quantity = lineId ? allocations[lineId] : undefined
    const lines = selected.lines.filter(line => Number(shipments[line.id]) > 0)
      .map(line => ({ lineId: line.id, quantity: shipments[line.id] }))
    if (action === 'allocate' && (!lineId || !quantity || Number(quantity) <= 0)) { setError('Enter a positive allocation quantity.'); return }
    if (action === 'ship' && (!shipmentReference.trim() || lines.length === 0)) { setError('Enter a shipment reference and at least one quantity.'); return }
    const summary = action === 'allocate' ? ` · ${quantity} for ${selected.lines.find(line => line.id === lineId)?.sku}`
      : action === 'ship' ? ` · ${lines.map(line => `${selected.lines.find(item => item.id === line.lineId)?.sku}: ${line.quantity}`).join(', ')}` : ''
    if (!window.confirm(`Confirm ${action} for ${selected.number}${summary}?`)) return
    setBusy(true); setError('')
    try {
      await post(`/${selected.id}/${action}`, action === 'allocate' ? { lineId, quantity }
        : action === 'ship' ? { reference: shipmentReference, lines } : {})
      if (action === 'ship') { setShipmentReference(''); setShipments({}) }
      if (action === 'allocate') setAllocations(old => ({ ...old, [lineId!]: '' }))
    } catch (cause) { setError(cause instanceof Error ? cause.message : `Could not ${action} sales order.`) }
    finally { setBusy(false) }
  }
  const preview = draft.lines.reduce((sum, line) => sum + Number(line.quantity || 0) * Number(line.unitPrice || 0), 0)
  return <section className="catalog-page procurement-page"><div className="catalog-heading"><div><p className="eyebrow">MILESTONE 6B · SALES</p><h1>Sales Orders</h1><p className="lead">{total} order{total === 1 ? '' : 's'}</p></div>
    {canWrite && <button className="primary-action" onClick={() => { setCreating(true); setSelected(null); setError('') }}>New sales order</button>}</div>
    <div className="catalog-filters"><label>Search number<input aria-label="Search sales" value={search} onChange={e => { setSearch(e.target.value); setPage(1) }} /></label>
      <label>Status<select aria-label="Sales status" value={status} onChange={e => { setStatus(e.target.value); setPage(1) }}><option value="">All statuses</option>{(['Draft', 'Confirmed', 'PartiallyShipped', 'Shipped', 'Cancelled'] as SalesStatus[]).map(value => <option key={value}>{value}</option>)}</select></label></div>
    {error && <p role="alert" className="error">{error}</p>}
    {loading ? <p role="status">Loading sales orders…</p> : rows.length === 0 ? <p>No sales orders found.</p> : <div className="catalog-table-wrap"><table className="catalog-table"><thead><tr><th>Number</th><th>Customer</th><th>Date</th><th>Total</th><th>Status</th><th></th></tr></thead><tbody>
      {rows.map(row => <tr key={row.id}><td>{row.number}</td><td>{row.customerCode}</td><td>{row.orderDate}</td><td>{row.totalAmount} {row.currency}</td><td>{row.status}</td><td><button onClick={() => void open(row.id)}>View</button></td></tr>)}</tbody></table></div>}
    <div className="catalog-pagination"><span>Page {page} of {Math.max(1, Math.ceil(total / 10))}</span><button disabled={page <= 1} onClick={() => setPage(page - 1)}>Previous</button><button disabled={page * 10 >= total} onClick={() => setPage(page + 1)}>Next</button></div>
    {creating && canWrite && <section className="catalog-editor"><div className="catalog-editor-head"><h2>New sales order</h2><button onClick={() => setCreating(false)}>Close</button></div><form onSubmit={create}><fieldset disabled={busy}>
      <label>Order number<input required maxLength={64} value={draft.number} onChange={e => setDraft(old => ({ ...old, number: e.target.value }))} /></label>
      <CustomerPicker value={draft.customerId} onChange={id => setDraft(old => ({ ...old, customerId: id }))} />
      <SearchPicker label="Shipping warehouse" resource="warehouses" value={draft.warehouseId} onChange={id => setDraft(old => ({ ...old, warehouseId: id }))} />
      <label>Order date<input type="date" required value={draft.orderDate} onChange={e => setDraft(old => ({ ...old, orderDate: e.target.value }))} /></label>
      <label>Expected date<input type="date" value={draft.expectedDate} onChange={e => setDraft(old => ({ ...old, expectedDate: e.target.value }))} /></label>
      <label>Currency<input required maxLength={3} value={draft.currency} onChange={e => setDraft(old => ({ ...old, currency: e.target.value }))} /></label>
      <label>Description<input maxLength={500} value={draft.description} onChange={e => setDraft(old => ({ ...old, description: e.target.value }))} /></label>
      <div className="order-lines"><h3>Order lines</h3>{draft.lines.map((line, index) => <div key={index} className="order-line">
        <SearchPicker label={`Finished product ${index + 1}`} resource="items" value={line.itemId} selectedLabel={line.sku} onChange={id => void chooseItem(index, id)} />
        <label>Quantity ({line.unitCode || 'base unit'})<input aria-label={`Sales quantity ${index + 1}`} type="number" required min="0.000001" step="0.000001" value={line.quantity} onChange={e => changeLine(index, { quantity: e.target.value })} /></label>
        <label>Unit price ({draft.currency})<input aria-label={`Sales price ${index + 1}`} type="number" required min="0" step="0.0001" value={line.unitPrice} onChange={e => changeLine(index, { unitPrice: e.target.value })} /></label>
        {draft.lines.length > 1 && <button type="button" onClick={() => setDraft(old => ({ ...old, lines: old.lines.filter((_, i) => i !== index) }))}>Remove line</button>}</div>)}
        <button type="button" onClick={() => setDraft(old => ({ ...old, lines: [...old.lines, blankLine()] }))}>Add line</button></div>
      <p>Estimated total: {preview.toFixed(4)} {draft.currency}</p><button type="submit" className="primary-action">{busy ? 'Creating…' : 'Create draft'}</button></fieldset></form></section>}
    {selected && <section className="catalog-editor"><div className="catalog-editor-head"><h2>{selected.number}</h2><button onClick={() => setSelected(null)}>Close</button></div>
      <p><strong>{selected.status}</strong> · {selected.customerCode} · {selected.customerName}</p>
      <p>Ordered {selected.orderDate}; expected {selected.expectedDate ?? '—'} · warehouse {selected.warehouseCode}</p>
      <p>Total {selected.totalAmount} {selected.currency}{selected.description ? ` · ${selected.description}` : ''}</p>
      <h3>Lines, demand and shipments</h3><table><thead><tr><th>Item</th><th>Ordered</th><th>Allocated</th><th>Open demand</th><th>Shipped</th><th>Remaining</th><th>Unit price</th></tr></thead><tbody>
        {selected.lines.map(line => <tr key={line.id}><td>{line.sku}</td><td>{line.quantity} {line.unitCode}</td><td>{line.allocatedQuantity}</td><td>{line.openDemand}</td><td>{line.shippedQuantity}</td><td>{line.remainingQuantity}</td><td>{line.unitPrice}</td></tr>)}</tbody></table>
      {canWrite && <div className="bom-actions">
        {selected.status === 'Draft' && <button disabled={busy} onClick={() => void transition('confirm')}>Confirm order</button>}
        {(selected.status === 'Confirmed' || selected.status === 'PartiallyShipped') && <div className="receipt-form"><h3>Allocate stock</h3>
          {selected.lines.filter(line => Number(line.openDemand) > 0).map(line => <label key={line.id}>{line.sku} to allocate ({line.unitCode}, open {line.openDemand})
            <input aria-label={`Allocate ${line.sku}`} type="number" min="0.000001" max={line.openDemand} step="0.000001" value={allocations[line.id] ?? ''} onChange={e => setAllocations(old => ({ ...old, [line.id]: e.target.value }))} />
            <button disabled={busy} onClick={() => void transition('allocate', line.id)}>Allocate {line.sku}</button></label>)}
          <h3>Ship allocated stock</h3><label>Unique shipment reference<input aria-label="Shipment reference" value={shipmentReference} onChange={e => setShipmentReference(e.target.value)} /></label>
          {selected.lines.filter(line => Number(line.allocatedQuantity) > Number(line.shippedQuantity)).map(line => <label key={line.id}>{line.sku} to ship ({line.unitCode}, allocated {Number(line.allocatedQuantity) - Number(line.shippedQuantity)})
            <input aria-label={`Ship ${line.sku}`} type="number" min="0" max={Number(line.allocatedQuantity) - Number(line.shippedQuantity)} step="0.000001" value={shipments[line.id] ?? ''} onChange={e => setShipments(old => ({ ...old, [line.id]: e.target.value }))} /></label>)}
          <button disabled={busy} onClick={() => void transition('ship')}>Post shipment</button></div>}
        {(selected.status === 'Draft' || selected.status === 'Confirmed') && selected.lines.every(line => Number(line.shippedQuantity) === 0) && <button disabled={busy} onClick={() => void transition('cancel')}>Cancel order</button>}
      </div>}
      <h3>Activity</h3>{selected.events.length === 0 ? <p>No events yet.</p> : <table><thead><tr><th>Time</th><th>Action</th><th>Shipment</th><th>Stock operations</th></tr></thead><tbody>
        {selected.events.map(event => <tr key={event.id}><td>{new Date(event.occurredAtUtc).toLocaleString()}</td><td>{event.kind}</td><td>{event.shipmentReference ?? '—'}</td><td>{event.inventoryOperationIds.length}</td></tr>)}</tbody></table>}
    </section>}
  </section>
}
