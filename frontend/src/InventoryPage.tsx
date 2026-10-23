import { useCallback, useEffect, useRef, useState, type FormEvent } from 'react'
import { catalogList, inventoryList, inventoryPost, type CatalogRecord, type InventoryBalance, type InventoryEntry, type InventoryOperation, type InventoryReservation, type PageResult } from './api'

type View = 'Balances' | 'History' | 'Post stock' | 'Transfer' | 'Reservations'
const views: View[] = ['Balances', 'History', 'Post stock', 'Transfer', 'Reservations']
const newKey = () => crypto.randomUUID()

export default function InventoryPage({ canWrite }: { canWrite: boolean }) {
  const [view, setView] = useState<View>('Balances')
  const [items, setItems] = useState<CatalogRecord[]>([])
  const [warehouses, setWarehouses] = useState<CatalogRecord[]>([])
  const [balances, setBalances] = useState<PageResult<InventoryBalance> | null>(null)
  const [entries, setEntries] = useState<PageResult<InventoryEntry> | null>(null)
  const [reservations, setReservations] = useState<PageResult<InventoryReservation> | null>(null)
  const [itemId, setItemId] = useState('')
  const [warehouseId, setWarehouseId] = useState('')
  const [targetId, setTargetId] = useState('')
  const [kind, setKind] = useState('receipts')
  const [quantity, setQuantity] = useState('')
  const [reason, setReason] = useState('')
  const [sourceReference, setSourceReference] = useState('')
  const [page, setPage] = useState(1)
  const [loading, setLoading] = useState(true)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState('')
  const [result, setResult] = useState<InventoryOperation | null>(null)
  const retryKeys = useRef(new Map<string, string>())
  const selectedItem = items.find(item => item.id === itemId)

  async function postWithRetryKey(path: string, body: object) {
    const signature = JSON.stringify({ path, body })
    let key = retryKeys.current.get(signature)
    if (!key) { key = newKey(); retryKeys.current.set(signature, key) }
    const operation = await inventoryPost(path, { ...body, idempotencyKey: key })
    retryKeys.current.delete(signature)
    return operation
  }

  const refresh = useCallback(async () => {
    setLoading(true); setError('')
    try {
      const query = new URLSearchParams({ page: String(page), pageSize: '20' })
      if (itemId) query.set('itemId', itemId)
      if (warehouseId) query.set('warehouseId', warehouseId)
      const [i, w, b, e, r] = await Promise.all([
        catalogList('items', new URLSearchParams({ pageSize: '100' })),
        catalogList('warehouses', new URLSearchParams({ pageSize: '100' })),
        inventoryList<InventoryBalance>('balances', query),
        inventoryList<InventoryEntry>('entries', query),
        inventoryList<InventoryReservation>('reservations', query),
      ])
      setItems(i.items); setWarehouses(w.items); setBalances(b); setEntries(e); setReservations(r)
    } catch (e) { setError(e instanceof Error ? e.message : 'Inventory request failed.') }
    finally { setLoading(false) }
  }, [itemId, warehouseId, page])
  useEffect(() => { void refresh() }, [refresh])

  async function submit(event: FormEvent) {
    event.preventDefault()
    if (!selectedItem || !warehouseId || !quantity.trim()) { setError('Choose an item, warehouse and quantity.'); return }
    if (view === 'Transfer' && (!targetId || targetId === warehouseId)) { setError('Choose a different target warehouse.'); return }
    const description = view === 'Transfer' ? 'transfer' : view === 'Reservations' ? 'reservation' : kind.replace('-', ' ')
    if (!window.confirm(`Confirm ${description} of ${quantity} ${selectedItem.baseUnitCode} for ${selectedItem.sku}?`)) return
    setBusy(true); setError(''); setResult(null)
    try {
      const body = { itemId, unitId: selectedItem.baseUnitId, quantity, reason, sourceReference }
      const operation = view === 'Transfer'
        ? await postWithRetryKey('transfers', { ...body, sourceWarehouseId: warehouseId, targetWarehouseId: targetId })
        : view === 'Reservations'
          ? await postWithRetryKey('reservations', { ...body, warehouseId })
          : await postWithRetryKey(kind, { ...body, warehouseId })
      setResult(operation); setQuantity(''); await refresh()
    } catch (e) { setError(e instanceof Error ? e.message : 'Inventory request failed.') }
    finally { setBusy(false) }
  }

  async function action(path: string, payload: object, description: string) {
    if (!window.confirm(`Confirm ${description}?`)) return
    setBusy(true); setError(''); setResult(null)
    try { setResult(await postWithRetryKey(path, payload)); await refresh() }
    catch (e) { setError(e instanceof Error ? e.message : 'Inventory request failed.') }
    finally { setBusy(false) }
  }

  return <>
    <p className="eyebrow">INVENTORY MANAGEMENT</p><h1>Inventory</h1>
    <div className="tabs">{views.map(v => <button key={v} className={view === v ? 'selected' : ''} onClick={() => { setView(v); setError(''); setResult(null) }}>{v}</button>)}</div>
    <div className="filters"><label>Item<select aria-label="Item" value={itemId} onChange={e => { setItemId(e.target.value); setPage(1) }}><option value="">All items</option>{items.map(item => <option key={item.id} value={item.id}>{item.sku} — {item.name}</option>)}</select></label>
      <label>Warehouse<select aria-label="Warehouse" value={warehouseId} onChange={e => { setWarehouseId(e.target.value); setPage(1) }}><option value="">All warehouses</option>{warehouses.map(w => <option key={w.id} value={w.id}>{w.code} — {w.name}</option>)}</select></label></div>
    {error && <p role="alert" className="error">{error}</p>}
    {result && <p role="status">{result.kind} completed. Reference: {result.idempotencyKey}. {result.balances.map(b => `${b.sku}/${b.warehouseCode}: available ${b.available} ${b.unitCode}`).join('; ')}</p>}
    {loading ? <p role="status">Loading inventory…</p> : <>
      {view === 'Balances' && (balances?.items.length ? <table><thead><tr><th>Item</th><th>Warehouse</th><th>On hand</th><th>Reserved</th><th>Available</th></tr></thead><tbody>{balances.items.map(b => <tr key={`${b.itemId}-${b.warehouseId}`}><td>{b.sku}</td><td>{b.warehouseCode}</td><td>{b.onHand} {b.unitCode}</td><td>{b.reserved} {b.unitCode}</td><td>{b.available} {b.unitCode}</td></tr>)}</tbody></table> : <p>No stock balances yet.</p>)}
      {view === 'History' && (entries?.items.length ? <table><thead><tr><th>Time</th><th>Type</th><th>Item</th><th>Warehouse</th><th>Change</th><th>Reference</th><th>Action</th></tr></thead><tbody>{entries.items.map(e => <tr key={e.id}><td>{new Date(e.occurredAtUtc).toLocaleString()}</td><td>{e.kind}</td><td>{e.sku}</td><td>{e.warehouseCode}</td><td>{e.quantityDelta} {e.unitCode}</td><td>{e.operationReference}</td><td>{canWrite && e.kind !== 'Reversal' && <button disabled={busy} onClick={() => action(`operations/${e.operationId}/reverse`, { reason: 'Manual correction' }, `reverse ${e.operationReference}`)}>Reverse</button>}</td></tr>)}</tbody></table> : <p>No stock movements yet.</p>)}
      {view === 'Reservations' && (reservations?.items.length ? <table><thead><tr><th>Item</th><th>Warehouse</th><th>Quantity</th><th>Remaining</th><th>Status</th><th>Action</th></tr></thead><tbody>{reservations.items.map(r => <tr key={r.id}><td>{r.sku}</td><td>{r.warehouseCode}</td><td>{r.quantity} {r.unitCode}</td><td>{r.remaining} {r.unitCode}</td><td>{r.status}</td><td>{canWrite && r.status === 'Active' && <><button disabled={busy} onClick={() => action(`reservations/${r.id}/consume`, { quantity: r.remaining, reason: 'Manual consumption' }, `consume ${r.remaining} ${r.unitCode}`)}>Consume remaining</button><button disabled={busy} onClick={() => action(`reservations/${r.id}/release`, { reason: 'Manual release' }, `release ${r.remaining} ${r.unitCode}`)}>Release</button></>}</td></tr>)}</tbody></table> : <p>No reservations yet.</p>)}
      {(['Balances', 'History', 'Reservations'] as View[]).includes(view) && <div className="pagination"><button disabled={page <= 1} onClick={() => setPage(page - 1)}>Previous</button><span>Page {page}</span><button disabled={page * 20 >= (view === 'Balances' ? balances?.total ?? 0 : view === 'History' ? entries?.total ?? 0 : reservations?.total ?? 0)} onClick={() => setPage(page + 1)}>Next</button></div>}
    </>}
    {canWrite && (view === 'Post stock' || view === 'Transfer' || view === 'Reservations') && <section className="editor"><h2>{view === 'Reservations' ? 'Create reservation' : view === 'Transfer' ? 'Transfer stock' : 'Post stock movement'}</h2><form onSubmit={submit}>
      {view === 'Post stock' && <label>Movement type<select aria-label="Movement type" value={kind} onChange={e => setKind(e.target.value)}><option value="opening-balances">Opening balance</option><option value="receipts">Receipt</option><option value="issues">Issue</option><option value="adjustments">Adjustment</option></select></label>}
      {view === 'Transfer' && <label>Target warehouse<select aria-label="Target warehouse" required value={targetId} onChange={e => setTargetId(e.target.value)}><option value="">Select warehouse</option>{warehouses.filter(w => w.isActive && w.id !== warehouseId).map(w => <option key={w.id} value={w.id}>{w.code} — {w.name}</option>)}</select></label>}
      <label>Quantity ({selectedItem?.baseUnitCode ?? 'base unit'})<input aria-label="Quantity" value={quantity} onChange={e => setQuantity(e.target.value)} required pattern="-?[0-9]+([.][0-9]{1,6})?" placeholder="0.000000" /></label>
      <label>Reason<input aria-label="Reason" value={reason} onChange={e => setReason(e.target.value)} required={kind === 'adjustments'} /></label>
      <label>Source reference<input aria-label="Source reference" value={sourceReference} onChange={e => setSourceReference(e.target.value)} /></label>
      <button type="submit" disabled={busy || !selectedItem || !warehouseId || !selectedItem.isActive || !warehouses.find(w => w.id === warehouseId)?.isActive}>{busy ? 'Posting…' : 'Review and post'}</button>
    </form></section>}
    {!canWrite && (view === 'Post stock' || view === 'Transfer') && <p>Viewer access is read only.</p>}
  </>
}
