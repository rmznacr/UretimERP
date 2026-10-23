import { useEffect, useState, type FormEvent } from 'react'
import { catalogGet, catalogList, catalogSave, type CatalogRecord, type CatalogResource, type PageResult } from './api'

type Draft = {
  sku: string; code: string; name: string; description: string; kind: string; baseUnitId: string
  supplierIds: string[]; symbol: string; companyName: string; contactName: string
  email: string; phone: string; isActive: boolean
}

const kinds = ['RawMaterial', 'SemiFinished', 'FinishedProduct', 'Consumable']
const titles: Record<CatalogResource, string> = {
  items: 'Products', units: 'Units', warehouses: 'Warehouses', suppliers: 'Suppliers',
}

function draftFrom(record?: CatalogRecord): Draft {
  return {
    sku: record?.sku ?? '', code: record?.code ?? '', name: record?.name ?? '',
    description: record?.description ?? '', kind: record?.kind ?? 'RawMaterial',
    baseUnitId: record?.baseUnitId ?? '', supplierIds: record?.supplierIds ?? [],
    symbol: record?.symbol ?? '', companyName: record?.companyName ?? '',
    contactName: record?.contactName ?? '', email: record?.email ?? '', phone: record?.phone ?? '',
    isActive: record?.isActive ?? true,
  }
}

async function allRecords(resource: CatalogResource): Promise<CatalogRecord[]> {
  const records: CatalogRecord[] = []
  let page = 1
  let result: PageResult<CatalogRecord>
  do {
    result = await catalogList(resource, new URLSearchParams({ page: String(page), pageSize: '100' }))
    records.push(...result.items)
    page += 1
  } while (records.length < result.total)
  return records
}

export default function CatalogPage({ resource, canWrite }: { resource: CatalogResource; canWrite: boolean }) {
  const [rows, setRows] = useState<CatalogRecord[]>([])
  const [total, setTotal] = useState(0)
  const [page, setPage] = useState(1)
  const [searchInput, setSearchInput] = useState('')
  const [search, setSearch] = useState('')
  const [active, setActive] = useState('')
  const [kind, setKind] = useState('')
  const [loading, setLoading] = useState(true)
  const [error, setError] = useState('')
  const [saveError, setSaveError] = useState('')
  const [saving, setSaving] = useState(false)
  const [refresh, setRefresh] = useState(0)
  const [selectedId, setSelectedId] = useState<string | null>(null)
  const [editorOpen, setEditorOpen] = useState(false)
  const [draft, setDraft] = useState<Draft>(draftFrom())
  const [units, setUnits] = useState<CatalogRecord[]>([])
  const [suppliers, setSuppliers] = useState<CatalogRecord[]>([])

  useEffect(() => {
    let current = true
    setLoading(true)
    setError('')
    const query = new URLSearchParams({ page: String(page), pageSize: '10' })
    if (search) query.set('search', search)
    if (active) query.set('active', active)
    if (kind && resource === 'items') query.set('kind', kind)
    catalogList(resource, query).then(result => {
      if (current) { setRows(result.items); setTotal(result.total) }
    }).catch((cause: Error) => { if (current) setError(cause.message) })
      .finally(() => { if (current) setLoading(false) })
    return () => { current = false }
  }, [resource, page, search, active, kind, refresh])

  useEffect(() => {
    if (resource !== 'items') return
    let current = true
    Promise.all([allRecords('units'), allRecords('suppliers')]).then(([loadedUnits, loadedSuppliers]) => {
      if (current) { setUnits(loadedUnits); setSuppliers(loadedSuppliers) }
    }).catch((cause: Error) => { if (current) setError(cause.message) })
    return () => { current = false }
  }, [resource, refresh])

  function update<K extends keyof Draft>(key: K, value: Draft[K]) {
    setDraft(previous => ({ ...previous, [key]: value }))
  }

  function create() {
    setSelectedId(null)
    setDraft(draftFrom())
    setSaveError('')
    setEditorOpen(true)
  }

  async function open(record: CatalogRecord) {
    setSaveError('')
    try {
      const detail = await catalogGet(resource, record.id)
      setSelectedId(detail.id)
      setDraft(draftFrom(detail))
      setEditorOpen(true)
    } catch (cause) { setError(cause instanceof Error ? cause.message : 'Could not load the record.') }
  }

  function payload(): object {
    switch (resource) {
      case 'items': return { sku: draft.sku, name: draft.name, description: draft.description,
        kind: draft.kind, baseUnitId: draft.baseUnitId, supplierIds: draft.supplierIds, isActive: draft.isActive }
      case 'units': return { code: draft.code, name: draft.name, symbol: draft.symbol, isActive: draft.isActive }
      case 'warehouses': return { code: draft.code, name: draft.name, description: draft.description, isActive: draft.isActive }
      case 'suppliers': return { code: draft.code, companyName: draft.companyName,
        contactName: draft.contactName, email: draft.email, phone: draft.phone, isActive: draft.isActive }
    }
  }

  async function save(event: FormEvent) {
    event.preventDefault()
    setSaveError('')
    setSaving(true)
    try {
      await catalogSave(resource, selectedId, payload())
      setEditorOpen(false)
      setRefresh(value => value + 1)
    } catch (cause) { setSaveError(cause instanceof Error ? cause.message : 'Could not save the record.') }
    finally { setSaving(false) }
  }

  const field = (key: keyof Draft, label: string, required = false, type = 'text', maxLength = 200) => (
    <label key={key}>{label}
      <input type={type} value={draft[key] as string} required={required} maxLength={maxLength}
        onChange={event => update(key, event.target.value)} />
    </label>
  )

  return <section className="catalog-page">
    <div className="catalog-heading"><div><p className="eyebrow">MILESTONE 2 · CATALOG</p><h1>{titles[resource]}</h1>
      <p className="lead">{total} record{total === 1 ? '' : 's'}</p></div>
      {canWrite && <button type="button" className="primary-action" onClick={create}>Add {titles[resource].slice(0, -1)}</button>}
    </div>
    <form className="catalog-filters" onSubmit={event => { event.preventDefault(); setPage(1); setSearch(searchInput.trim()) }}>
      <label>Search<input value={searchInput} onChange={event => setSearchInput(event.target.value)} placeholder="Code or name" maxLength={100} /></label>
      {resource === 'items' && <label>Type<select value={kind} onChange={event => { setPage(1); setKind(event.target.value) }}><option value="">All types</option>{kinds.map(value => <option key={value}>{value}</option>)}</select></label>}
      <label>Status<select value={active} onChange={event => { setPage(1); setActive(event.target.value) }}><option value="">All</option><option value="true">Active</option><option value="false">Inactive</option></select></label>
      <button type="submit">Search</button>
    </form>
    {error && <p role="alert" className="error">{error}</p>}
    {loading ? <p role="status">Loading {titles[resource].toLowerCase()}…</p> : rows.length === 0 ?
      <div className="catalog-empty">No records found.</div> :
      <div className="catalog-table-wrap"><table className="catalog-table"><thead><tr><th>Code</th><th>Name</th><th>Details</th><th>Status</th><th></th></tr></thead><tbody>
        {rows.map(row => <tr key={row.id}><td><strong>{row.sku ?? row.code}</strong></td><td>{row.companyName ?? row.name}</td>
          <td>{resource === 'items' ? `${row.kind} · ${row.baseUnitCode}` : resource === 'units' ? row.symbol : resource === 'suppliers' ? row.email : row.description}</td>
          <td>{row.isActive ? 'Active' : 'Inactive'}</td><td><button type="button" onClick={() => open(row)}>{canWrite ? 'View / edit' : 'View'}</button></td></tr>)}
      </tbody></table></div>}
    <div className="catalog-pagination"><span>Page {page} of {Math.max(1, Math.ceil(total / 10))}</span>
      <button type="button" disabled={page <= 1} onClick={() => setPage(value => value - 1)}>Previous</button>
      <button type="button" disabled={page * 10 >= total} onClick={() => setPage(value => value + 1)}>Next</button></div>

    {editorOpen && <div className="catalog-editor"><div className="catalog-editor-head"><h2>{selectedId ? (canWrite ? 'Record details and edit' : 'Record details') : `Add ${titles[resource].slice(0, -1)}`}</h2>
      <button type="button" onClick={() => setEditorOpen(false)}>Close</button></div>
      <form onSubmit={save}><fieldset disabled={!canWrite || saving}>
        {resource === 'items' && <>
          {field('sku', 'SKU', true, 'text', 64)}{field('name', 'Name', true)}
          <label>Description<textarea value={draft.description} maxLength={1000} onChange={event => update('description', event.target.value)} /></label>
          <label>Type<select value={draft.kind} onChange={event => update('kind', event.target.value)}>{kinds.map(value => <option key={value}>{value}</option>)}</select></label>
          <label>Base unit<select required value={draft.baseUnitId} onChange={event => update('baseUnitId', event.target.value)}><option value="">Select a unit</option>
            {units.filter(unit => unit.isActive || unit.id === draft.baseUnitId).map(unit => <option key={unit.id} value={unit.id}>{unit.code} · {unit.name}</option>)}</select></label>
          <div className="supplier-options"><strong>Suppliers</strong>{suppliers.length === 0 && <span>No suppliers available.</span>}
            {suppliers.map(supplier => <label key={supplier.id}><input type="checkbox" checked={draft.supplierIds.includes(supplier.id)}
              onChange={event => update('supplierIds', event.target.checked ? [...draft.supplierIds, supplier.id] : draft.supplierIds.filter(id => id !== supplier.id))} />{supplier.companyName} ({supplier.code})</label>)}</div>
        </>}
        {resource === 'units' && <>{field('code', 'Code', true, 'text', 32)}{field('name', 'Name', true, 'text', 100)}{field('symbol', 'Symbol', true, 'text', 16)}</>}
        {resource === 'warehouses' && <>{field('code', 'Code', true, 'text', 32)}{field('name', 'Name', true)}
          <label>Description<textarea value={draft.description} maxLength={1000} onChange={event => update('description', event.target.value)} /></label></>}
        {resource === 'suppliers' && <>{field('code', 'Code', true, 'text', 32)}{field('companyName', 'Company name', true)}
          {field('contactName', 'Contact name')}{field('email', 'Email', false, 'email', 254)}{field('phone', 'Phone', false, 'tel', 50)}</>}
        <label className="active-field"><input type="checkbox" checked={draft.isActive} onChange={event => update('isActive', event.target.checked)} />Active</label>
        {saveError && <p role="alert" className="error">{saveError}</p>}
        {canWrite && <button type="submit" className="primary-action" disabled={saving}>{saving ? 'Saving…' : 'Save'}</button>}
      </fieldset></form>
    </div>}
  </section>
}
