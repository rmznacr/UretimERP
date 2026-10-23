import { useEffect, useState, type FormEvent } from 'react'
import { bomCalculate, bomGet, bomList, bomWrite, catalogList,
  type Bom, type BomCalculation, type BomTree, type CatalogRecord, type CatalogResource } from './api'

type LineDraft = { componentItemId: string; quantity: string; unitId: string; childBomId: string }
type Draft = { productId: string; code: string; version: string; baseQuantity: string; baseUnitId: string; lines: LineDraft[] }
const newLine = (): LineDraft => ({ componentItemId: '', quantity: '1', unitId: '', childBomId: '' })
const newDraft = (): Draft => ({ productId: '', code: '', version: '1', baseQuantity: '1', baseUnitId: '', lines: [newLine()] })

async function allCatalog(resource: CatalogResource): Promise<CatalogRecord[]> {
  const records: CatalogRecord[] = []
  for (let page = 1; ; page++) {
    const result = await catalogList(resource, new URLSearchParams({ page: String(page), pageSize: '100' }))
    records.push(...result.items)
    if (result.items.length === 0 || records.length >= result.total) return records
  }
}

async function allBomVersions(): Promise<Bom[]> {
  const records: Bom[] = []
  for (let page = 1; ; page++) {
    const result = await bomList(new URLSearchParams({ page: String(page), pageSize: '100' }))
    records.push(...result.items)
    if (result.items.length === 0 || records.length >= result.total) return records
  }
}

function Tree({ node }: { node: BomTree }) {
  return <li><strong>{node.productSku} v{node.version}</strong> · {node.quantity} {node.unitCode}
    {node.lines.length > 0 && <ul>{node.lines.map((line, index) => <li key={`${line.componentItemId}-${index}`}>
      {line.componentSku} · {line.quantity} {line.unitCode}{line.child && <ul><Tree node={line.child} /></ul>}
    </li>)}</ul>}
  </li>
}

export default function BomPage({ canWrite }: { canWrite: boolean }) {
  const [rows, setRows] = useState<Bom[]>([])
  const [total, setTotal] = useState(0)
  const [page, setPage] = useState(1)
  const [searchInput, setSearchInput] = useState('')
  const [search, setSearch] = useState('')
  const [status, setStatus] = useState('')
  const [productFilter, setProductFilter] = useState('')
  const [items, setItems] = useState<CatalogRecord[]>([])
  const [versions, setVersions] = useState<Bom[]>([])
  const [selected, setSelected] = useState<Bom | null>(null)
  const [editing, setEditing] = useState(false)
  const [draft, setDraft] = useState<Draft>(newDraft())
  const [quantity, setQuantity] = useState('1')
  const [calculation, setCalculation] = useState<BomCalculation | null>(null)
  const [nextVersion, setNextVersion] = useState('')
  const [makeDefault, setMakeDefault] = useState(true)
  const [loading, setLoading] = useState(true)
  const [saving, setSaving] = useState(false)
  const [error, setError] = useState('')
  const [actionError, setActionError] = useState('')
  const [refresh, setRefresh] = useState(0)

  useEffect(() => {
    let current = true
    setLoading(true); setError('')
    const query = new URLSearchParams({ page: String(page), pageSize: '10' })
    if (search) query.set('search', search)
    if (status) query.set('status', status)
    if (productFilter) query.set('productId', productFilter)
    bomList(query).then(result => { if (current) { setRows(result.items); setTotal(result.total) } })
      .catch((cause: Error) => { if (current) setError(cause.message) })
      .finally(() => { if (current) setLoading(false) })
    return () => { current = false }
  }, [page, search, status, productFilter, refresh])

  useEffect(() => {
    let current = true
    Promise.all([allCatalog('items'), allBomVersions()]).then(([loadedItems, loadedBoms]) => {
      if (current) { setItems(loadedItems); setVersions(loadedBoms) }
    }).catch((cause: Error) => { if (current) setError(cause.message) })
    return () => { current = false }
  }, [refresh])

  function chooseProduct(id: string) {
    const item = items.find(value => value.id === id)
    setDraft(old => ({ ...old, productId: id, baseUnitId: item?.baseUnitId ?? '' }))
  }

  function changeLine(index: number, values: Partial<LineDraft>) {
    setDraft(old => ({ ...old, lines: old.lines.map((line, position) => position === index ? { ...line, ...values } : line) }))
  }

  async function open(id: string) {
    setActionError(''); setCalculation(null)
    try {
      const bom = await bomGet(id)
      setSelected(bom); setEditing(false); setNextVersion(String(bom.version + 1))
      setDraft({ productId: bom.productId, code: bom.code, version: String(bom.version),
        baseQuantity: String(bom.baseQuantity), baseUnitId: bom.baseUnitId,
        lines: bom.lines.map(line => ({ componentItemId: line.componentItemId, quantity: String(line.quantity),
          unitId: line.unitId, childBomId: line.childBomId ?? '' })) })
    } catch (cause) { setError(cause instanceof Error ? cause.message : 'Could not load the BOM.') }
  }

  function create() {
    setSelected(null); setEditing(true); setDraft(newDraft()); setActionError(''); setCalculation(null)
  }

  async function act(operation: () => Promise<Bom>) {
    setActionError(''); setSaving(true)
    try { const bom = await operation(); setRefresh(value => value + 1); await open(bom.id) }
    catch (cause) { setActionError(cause instanceof Error ? cause.message : 'BOM action failed.') }
    finally { setSaving(false) }
  }

  function save(event: FormEvent) {
    event.preventDefault()
    const lines = draft.lines.map(line => ({ componentItemId: line.componentItemId, quantity: line.quantity,
      unitId: line.unitId, childBomId: line.childBomId || null }))
    if (selected) act(() => bomWrite(`/${selected.id}`, { baseQuantity: draft.baseQuantity,
      baseUnitId: draft.baseUnitId, lines, revision: selected.revision }, 'PUT'))
    else act(() => bomWrite('/', { productId: draft.productId, code: draft.code, version: Number(draft.version),
      baseQuantity: draft.baseQuantity, baseUnitId: draft.baseUnitId, lines }))
  }

  async function calculate(event: FormEvent) {
    event.preventDefault(); setActionError('')
    if (!selected) return
    try { setCalculation(await bomCalculate(selected.id, quantity)) }
    catch (cause) { setActionError(cause instanceof Error ? cause.message : 'Calculation failed.') }
  }

  return <section className="catalog-page bom-page">
    <div className="catalog-heading"><div><p className="eyebrow">MILESTONE 3 · MANUFACTURING</p><h1>Bills of Materials</h1>
      <p className="lead">{total} recipe version{total === 1 ? '' : 's'}</p></div>
      {canWrite && <button className="primary-action" type="button" onClick={create}>Add BOM</button>}</div>
    <form className="catalog-filters" onSubmit={event => { event.preventDefault(); setPage(1); setSearch(searchInput.trim()) }}>
      <label>Search code<input value={searchInput} onChange={event => setSearchInput(event.target.value)} /></label>
      <label>Product<select value={productFilter} onChange={event => { setPage(1); setProductFilter(event.target.value) }}><option value="">All products</option>
        {items.filter(item => item.kind === 'FinishedProduct' || item.kind === 'SemiFinished').map(item => <option key={item.id} value={item.id}>{item.sku}</option>)}</select></label>
      <label>Status<select value={status} onChange={event => { setPage(1); setStatus(event.target.value) }}><option value="">All statuses</option>
        {['Draft', 'Released', 'Archived'].map(value => <option key={value}>{value}</option>)}</select></label>
      <button type="submit">Search</button>
    </form>
    {error && <p role="alert" className="error">{error}</p>}
    {loading ? <p role="status">Loading BOMs…</p> : rows.length === 0 ? <div className="catalog-empty">No BOMs found.</div> :
      <div className="catalog-table-wrap"><table className="catalog-table"><thead><tr><th>Code</th><th>Product</th><th>Version</th><th>Status</th><th></th></tr></thead>
        <tbody>{rows.map(row => <tr key={row.id}><td>{row.code}</td><td>{row.productSku}</td><td>{row.version}</td>
          <td>{row.status}{row.isDefault ? ' · Default' : ''}</td><td><button type="button" onClick={() => open(row.id)}>View</button></td></tr>)}</tbody></table></div>}
    <div className="catalog-pagination"><span>Page {page} of {Math.max(1, Math.ceil(total / 10))}</span>
      <button type="button" disabled={page <= 1} onClick={() => setPage(value => value - 1)}>Previous</button>
      <button type="button" disabled={page * 10 >= total} onClick={() => setPage(value => value + 1)}>Next</button></div>

    {(selected || editing) && <div className="catalog-editor"><div className="catalog-editor-head"><h2>{selected ? `${selected.code} · v${selected.version}` : 'New BOM'}</h2>
      <button type="button" onClick={() => { setSelected(null); setEditing(false); setCalculation(null) }}>Close</button></div>
      {selected && <p>Status: <strong>{selected.status}</strong>{selected.isDefault ? ' · Default' : ''} · Revision {selected.revision}<br />
        Created {new Date(selected.createdAtUtc).toLocaleString()} · Updated {new Date(selected.updatedAtUtc).toLocaleString()}</p>}
      {actionError && <p role="alert" className="error">{actionError}</p>}
      {(!selected || selected.status === 'Draft') && <form onSubmit={save}><fieldset disabled={!canWrite || saving}>
        <label>Product<select required disabled={!!selected} value={draft.productId} onChange={event => chooseProduct(event.target.value)}>
          <option value="">Select a product</option>{items.filter(item => (item.isActive && (item.kind === 'FinishedProduct' || item.kind === 'SemiFinished')) || item.id === draft.productId)
            .map(item => <option key={item.id} value={item.id}>{item.sku} · {item.name}</option>)}</select></label>
        <label>Recipe code<input required disabled={!!selected} value={draft.code} onChange={event => setDraft(old => ({ ...old, code: event.target.value }))} /></label>
        <label>Version<input required disabled={!!selected} type="number" min="1" step="1" value={draft.version} onChange={event => setDraft(old => ({ ...old, version: event.target.value }))} /></label>
        <label>Base quantity<input required type="number" min="0.000001" step="0.000001" value={draft.baseQuantity} onChange={event => setDraft(old => ({ ...old, baseQuantity: event.target.value }))} /></label>
        <p>Base unit: {items.find(item => item.id === draft.productId)?.baseUnitCode ?? 'Choose a product'}</p>
        <h3>Components</h3>{draft.lines.map((line, index) => <div className="bom-line" key={index}>
          <label>Component {index + 1}<select required value={line.componentItemId} onChange={event => {
            const item = items.find(value => value.id === event.target.value)
            changeLine(index, { componentItemId: event.target.value, unitId: item?.baseUnitId ?? '', childBomId: '' })
          }}><option value="">Select a component</option>{items.filter(item => (item.isActive && item.id !== draft.productId) || item.id === line.componentItemId)
            .map(item => <option key={item.id} value={item.id}>{item.sku} · {item.name}</option>)}</select></label>
          <label>Quantity<input required type="number" min="0.000001" step="0.000001" value={line.quantity} onChange={event => changeLine(index, { quantity: event.target.value })} /></label>
          <span>Unit: {items.find(item => item.id === line.componentItemId)?.baseUnitCode ?? '—'}</span>
          <label>Sub BOM version<select value={line.childBomId} onChange={event => changeLine(index, { childBomId: event.target.value })}>
            <option value="">No sub BOM</option>{versions.filter(bom => bom.status === 'Released' && bom.productId === line.componentItemId).map(bom =>
              <option key={bom.id} value={bom.id}>{bom.code} · v{bom.version}</option>)}</select></label>
          {canWrite && draft.lines.length > 1 && <button type="button" onClick={() => setDraft(old => ({ ...old, lines: old.lines.filter((_, position) => position !== index) }))}>Remove line</button>}
        </div>)}
        {canWrite && <><button type="button" onClick={() => setDraft(old => ({ ...old, lines: [...old.lines, newLine()] }))}>Add component</button>
          <button type="submit" className="primary-action" disabled={saving}>{saving ? 'Saving…' : 'Save draft'}</button></>}
      </fieldset></form>}
      {selected && <>
        {selected.status !== 'Draft' && <div><h3>Components</h3><ul>{selected.lines.map(line => <li key={line.id}>{line.componentSku} · {line.quantity} {line.unitCode}
          {line.childBomId && ` · sub BOM v${versions.find(bom => bom.id === line.childBomId)?.version ?? '?'}${versions.find(bom => bom.id === line.childBomId)?.status === 'Archived' ? ' (Archived)' : ''}`}</li>)}</ul></div>}
        {canWrite && selected.status === 'Draft' && <div className="bom-actions"><label><input type="checkbox" checked={makeDefault} onChange={event => setMakeDefault(event.target.checked)} />Make default on release</label>
          <button type="button" disabled={saving} onClick={() => act(() => bomWrite(`/${selected.id}/release`, { revision: selected.revision, makeDefault }))}>Release</button></div>}
        {canWrite && selected.status === 'Released' && <div className="bom-actions"><label>New version<input type="number" min="1" step="1" value={nextVersion} onChange={event => setNextVersion(event.target.value)} /></label>
          <button type="button" disabled={saving} onClick={() => act(() => bomWrite(`/${selected.id}/versions`, { version: Number(nextVersion) }))}>Create draft version</button>
          <button type="button" disabled={saving} onClick={() => act(() => bomWrite(`/${selected.id}/archive`, { revision: selected.revision }))}>Archive</button></div>}
        {selected.status !== 'Draft' && <><form className="bom-actions" onSubmit={calculate}><label>Production quantity<input required type="number" min="0.000001" step="0.000001" value={quantity} onChange={event => setQuantity(event.target.value)} /></label>
          <button type="submit">Calculate materials</button></form>
          {calculation && <div className="bom-calculation"><h3>BOM hierarchy</h3><ul><Tree node={calculation.tree} /></ul><h3>Total materials</h3>
            {calculation.materials.length === 0 ? <p>No leaf materials.</p> : <ul>{calculation.materials.map(material => <li key={`${material.itemId}-${material.unitId}`}>{material.sku}: {material.quantity} {material.unitCode}</li>)}</ul>}</div>}</>}
      </>}
    </div>}
  </section>
}
