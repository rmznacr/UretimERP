import { useEffect, useRef, useState, type FormEvent } from 'react'
import { catalogGet, purchaseGet, purchaseList, purchasePost, type PurchaseOrder, type PurchaseStatus } from './api'
import { SearchPicker } from './ProductionOrdersPage'

type LineDraft = { itemId: string; unitId: string; unitCode: string; sku: string; quantity: string; unitPrice: string }
const blankLine = (): LineDraft => ({ itemId: '', unitId: '', unitCode: '', sku: '', quantity: '1', unitPrice: '0' })
const today = () => new Date().toISOString().slice(0, 10)
const blank = () => ({ number: '', supplierId: '', warehouseId: '', orderDate: today(), expectedDate: '',
  currency: 'TRY', description: '', lines: [blankLine()] })

export default function ProcurementPage({ canWrite }: { canWrite: boolean }) {
  const [rows, setRows] = useState<PurchaseOrder[]>([])
  const [total, setTotal] = useState(0)
  const [page, setPage] = useState(1)
  const [search, setSearch] = useState('')
  const [status, setStatus] = useState('')
  const [selected, setSelected] = useState<PurchaseOrder | null>(null)
  const [creating, setCreating] = useState(false)
  const [draft, setDraft] = useState(blank)
  const [receiptReference, setReceiptReference] = useState('')
  const [received, setReceived] = useState<Record<string, string>>({})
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
    purchaseList(query).then(result => { if (current) { setRows(result.items); setTotal(result.total) } })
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
    const result = await purchasePost(path, { ...body, idempotencyKey: key })
    retryKeys.current.delete(signature)
    setSelected(result); setCreating(false); setRefresh(value => value + 1)
    return result
  }
  async function create(event: FormEvent) {
    event.preventDefault(); setError('')
    if (!draft.supplierId || !draft.warehouseId || draft.lines.some(line => !line.itemId || !line.unitId)) {
      setError('Choose a supplier, warehouse and item for every line.'); return
    }
    setBusy(true)
    try {
      await post('/', { ...draft, expectedDate: draft.expectedDate || null,
        lines: draft.lines.map(line => ({ itemId: line.itemId, unitId: line.unitId, quantity: line.quantity, unitPrice: line.unitPrice })) })
      setDraft(blank())
    } catch (cause) { setError(cause instanceof Error ? cause.message : 'Could not create purchase order.') }
    finally { setBusy(false) }
  }
  async function open(id: string) {
    setError('')
    try { setSelected(await purchaseGet(id)); setCreating(false); setReceived({}) }
    catch (cause) { setError(cause instanceof Error ? cause.message : 'Could not load purchase order.') }
  }
  async function transition(action: 'confirm' | 'cancel' | 'receive') {
    if (!selected) return
    const receiptLines = selected.lines.filter(line => Number(received[line.id]) > 0)
      .map(line => ({ lineId: line.id, quantity: received[line.id] }))
    if (action === 'receive' && (!receiptReference.trim() || receiptLines.length === 0)) {
      setError('Enter a receipt reference and at least one positive quantity.'); return
    }
    const summary = receiptLines.map(line => `${selected.lines.find(item => item.id === line.lineId)?.sku}: ${line.quantity}`).join(', ')
    if (!window.confirm(`Confirm ${action} for ${selected.number}${summary ? ` (${summary})` : ''}?`)) return
    setBusy(true); setError('')
    try {
      await post(`/${selected.id}/${action}`, action === 'receive'
        ? { reference: receiptReference, lines: receiptLines } : {})
      if (action === 'receive') { setReceiptReference(''); setReceived({}) }
    } catch (cause) { setError(cause instanceof Error ? cause.message : `Could not ${action} purchase order.`) }
    finally { setBusy(false) }
  }
  const preview = draft.lines.reduce((sum, line) => sum + Number(line.quantity || 0) * Number(line.unitPrice || 0), 0)
  return <section className="catalog-page procurement-page">
    <div className="catalog-heading"><div><p className="eyebrow">MILESTONE 6A · PROCUREMENT</p><h1>Purchase Orders</h1>
      <p className="lead">{total} order{total === 1 ? '' : 's'}</p></div>
      {canWrite && <button type="button" className="primary-action" onClick={() => { setCreating(true); setSelected(null); setError('') }}>New purchase order</button>}</div>
    <div className="catalog-filters"><label>Search number<input aria-label="Search purchases" value={search} onChange={event => { setSearch(event.target.value); setPage(1) }} /></label>
      <label>Status<select aria-label="Purchase status" value={status} onChange={event => { setStatus(event.target.value); setPage(1) }}>
        <option value="">All statuses</option>{(['Draft', 'Confirmed', 'PartiallyReceived', 'Received', 'Cancelled'] as PurchaseStatus[]).map(value => <option key={value}>{value}</option>)}</select></label></div>
    {error && <p role="alert" className="error">{error}</p>}
    {loading ? <p role="status">Loading purchase orders…</p> : rows.length === 0 ? <p>No purchase orders found.</p> :
      <div className="catalog-table-wrap"><table className="catalog-table"><thead><tr><th>Number</th><th>Supplier</th><th>Date</th><th>Total</th><th>Status</th><th></th></tr></thead><tbody>
        {rows.map(row => <tr key={row.id}><td>{row.number}</td><td>{row.supplierCode}</td><td>{row.orderDate}</td>
          <td>{row.totalAmount} {row.currency}</td><td>{row.status}</td><td><button type="button" onClick={() => void open(row.id)}>View</button></td></tr>)}</tbody></table></div>}
    <div className="catalog-pagination"><span>Page {page} of {Math.max(1, Math.ceil(total / 10))}</span>
      <button disabled={page <= 1} onClick={() => setPage(page - 1)}>Previous</button><button disabled={page * 10 >= total} onClick={() => setPage(page + 1)}>Next</button></div>
    {creating && canWrite && <section className="catalog-editor"><div className="catalog-editor-head"><h2>New purchase order</h2><button onClick={() => setCreating(false)}>Close</button></div>
      <form onSubmit={create}><fieldset disabled={busy}><label>Order number<input required maxLength={64} value={draft.number} onChange={event => setDraft(old => ({ ...old, number: event.target.value }))} /></label>
        <SearchPicker label="Supplier" resource="suppliers" value={draft.supplierId} onChange={id => setDraft(old => ({ ...old, supplierId: id }))} />
        <SearchPicker label="Receiving warehouse" resource="warehouses" value={draft.warehouseId} onChange={id => setDraft(old => ({ ...old, warehouseId: id }))} />
        <label>Order date<input required type="date" value={draft.orderDate} onChange={event => setDraft(old => ({ ...old, orderDate: event.target.value }))} /></label>
        <label>Expected date<input type="date" value={draft.expectedDate} onChange={event => setDraft(old => ({ ...old, expectedDate: event.target.value }))} /></label>
        <label>Currency<input required maxLength={3} value={draft.currency} onChange={event => setDraft(old => ({ ...old, currency: event.target.value }))} /></label>
        <label>Description<input maxLength={500} value={draft.description} onChange={event => setDraft(old => ({ ...old, description: event.target.value }))} /></label>
        <div className="order-lines"><h3>Order lines</h3>{draft.lines.map((line, index) => <div key={index} className="order-line">
          <SearchPicker label={`Item ${index + 1}`} resource="items" value={line.itemId} selectedLabel={line.sku} onChange={id => void chooseItem(index, id)} />
          <label>Quantity ({line.unitCode || 'base unit'})<input aria-label={`Quantity ${index + 1}`} type="number" required min="0.000001" step="0.000001" value={line.quantity} onChange={event => changeLine(index, { quantity: event.target.value })} /></label>
          <label>Unit price ({draft.currency})<input aria-label={`Unit price ${index + 1}`} type="number" required min="0" step="0.0001" value={line.unitPrice} onChange={event => changeLine(index, { unitPrice: event.target.value })} /></label>
          {draft.lines.length > 1 && <button type="button" onClick={() => setDraft(old => ({ ...old, lines: old.lines.filter((_, i) => i !== index) }))}>Remove line</button>}</div>)}
          <button type="button" onClick={() => setDraft(old => ({ ...old, lines: [...old.lines, blankLine()] }))}>Add line</button></div>
        <p>Estimated total: {preview.toFixed(4)} {draft.currency}</p>
        <button type="submit" className="primary-action" disabled={busy}>{busy ? 'Creating…' : 'Create draft'}</button></fieldset></form></section>}
    {selected && <section className="catalog-editor"><div className="catalog-editor-head"><h2>{selected.number}</h2><button onClick={() => setSelected(null)}>Close</button></div>
      <p><strong>{selected.status}</strong> · {selected.supplierCode} · {selected.supplierName}</p>
      <p>Ordered {selected.orderDate}; expected {selected.expectedDate ?? '—'} · warehouse {selected.warehouseCode}</p>
      <p>Total {selected.totalAmount} {selected.currency}{selected.description ? ` · ${selected.description}` : ''}</p>
      <h3>Lines and receipts</h3><table><thead><tr><th>Item</th><th>Ordered</th><th>Received</th><th>Remaining</th><th>Unit price</th><th>Total</th></tr></thead><tbody>
        {selected.lines.map(line => <tr key={line.id}><td>{line.sku}</td><td>{line.quantity} {line.unitCode}</td><td>{line.receivedQuantity}</td>
          <td>{line.remainingQuantity}</td><td>{line.unitPrice}</td><td>{line.lineTotal}</td></tr>)}</tbody></table>
      {canWrite && <div className="bom-actions">
        {selected.status === 'Draft' && <button disabled={busy} onClick={() => void transition('confirm')}>Confirm order</button>}
        {(selected.status === 'Confirmed' || selected.status === 'PartiallyReceived') && <div className="receipt-form"><h3>Record receipt</h3>
          <label>Unique receipt reference<input aria-label="Receipt reference" value={receiptReference} onChange={event => setReceiptReference(event.target.value)} /></label>
          {selected.lines.filter(line => Number(line.remainingQuantity) > 0).map(line => <label key={line.id}>{line.sku} received ({line.unitCode}, max {line.remainingQuantity})
            <input aria-label={`Receive ${line.sku}`} type="number" min="0" max={line.remainingQuantity} step="0.000001" value={received[line.id] ?? ''}
              onChange={event => setReceived(old => ({ ...old, [line.id]: event.target.value }))} /></label>)}
          <button disabled={busy} onClick={() => void transition('receive')}>Post receipt</button></div>}
        {(selected.status === 'Draft' || selected.status === 'Confirmed') && selected.lines.every(line => Number(line.receivedQuantity) === 0) &&
          <button disabled={busy} onClick={() => void transition('cancel')}>Cancel order</button>}
      </div>}
      <h3>Activity</h3>{selected.events.length === 0 ? <p>No events yet.</p> : <table><thead><tr><th>Time</th><th>Action</th><th>Receipt</th><th>Stock operations</th></tr></thead><tbody>
        {selected.events.map(event => <tr key={event.id}><td>{new Date(event.occurredAtUtc).toLocaleString()}</td><td>{event.kind}</td>
          <td>{event.receiptReference ?? '—'}</td><td>{event.inventoryOperationIds.length}</td></tr>)}</tbody></table>}
    </section>}
  </section>
}
