import { useEffect, useState, type FormEvent } from 'react'
import { customerList, customerSave, type Customer } from './api'

const blank = (): Omit<Customer, 'id'> => ({ code: '', companyName: '', contactName: '', email: '', phone: '', isActive: true })

export default function CustomersPage({ canWrite }: { canWrite: boolean }) {
  const [rows, setRows] = useState<Customer[]>([])
  const [total, setTotal] = useState(0)
  const [page, setPage] = useState(1)
  const [search, setSearch] = useState('')
  const [active, setActive] = useState('')
  const [editing, setEditing] = useState<string | null | undefined>()
  const [draft, setDraft] = useState(blank)
  const [loading, setLoading] = useState(true)
  const [busy, setBusy] = useState(false)
  const [error, setError] = useState('')
  const [refresh, setRefresh] = useState(0)

  useEffect(() => {
    let current = true
    setLoading(true); setError('')
    const query = new URLSearchParams({ page: String(page), pageSize: '10' })
    if (search) query.set('search', search)
    if (active) query.set('active', active)
    customerList(query).then(result => { if (current) { setRows(result.items); setTotal(result.total) } })
      .catch((cause: Error) => { if (current) setError(cause.message) })
      .finally(() => { if (current) setLoading(false) })
    return () => { current = false }
  }, [page, search, active, refresh])

  async function save(event: FormEvent) {
    event.preventDefault(); setBusy(true); setError('')
    try { await customerSave(editing ?? null, draft); setEditing(undefined); setRefresh(value => value + 1) }
    catch (cause) { setError(cause instanceof Error ? cause.message : 'Could not save customer.') }
    finally { setBusy(false) }
  }

  return <section className="catalog-page"><div className="catalog-heading"><div><p className="eyebrow">MILESTONE 6B · SALES</p><h1>Customers</h1>
    <p className="lead">{total} customer{total === 1 ? '' : 's'}</p></div>{canWrite && <button className="primary-action" onClick={() => { setDraft(blank()); setEditing(null) }}>New customer</button>}</div>
    <div className="catalog-filters"><label>Search code or company<input aria-label="Search customers" value={search} onChange={e => { setSearch(e.target.value); setPage(1) }} /></label>
      <label>Status<select aria-label="Customer status" value={active} onChange={e => { setActive(e.target.value); setPage(1) }}><option value="">All</option><option value="true">Active</option><option value="false">Inactive</option></select></label></div>
    {error && <p role="alert" className="error">{error}</p>}
    {loading ? <p role="status">Loading customers…</p> : rows.length === 0 ? <p>No customers found.</p> : <div className="catalog-table-wrap"><table className="catalog-table"><thead><tr><th>Code</th><th>Company</th><th>Contact</th><th>Status</th><th></th></tr></thead><tbody>
      {rows.map(row => <tr key={row.id}><td>{row.code}</td><td>{row.companyName}</td><td>{row.contactName ?? '—'}<br />{row.email ?? ''}</td><td>{row.isActive ? 'Active' : 'Inactive'}</td><td>{canWrite && <button onClick={() => { setDraft({ code: row.code, companyName: row.companyName, contactName: row.contactName, email: row.email, phone: row.phone, isActive: row.isActive }); setEditing(row.id) }}>Edit</button>}</td></tr>)}</tbody></table></div>}
    <div className="catalog-pagination"><span>Page {page} of {Math.max(1, Math.ceil(total / 10))}</span><button disabled={page <= 1} onClick={() => setPage(page - 1)}>Previous</button><button disabled={page * 10 >= total} onClick={() => setPage(page + 1)}>Next</button></div>
    {editing !== undefined && canWrite && <section className="catalog-editor"><div className="catalog-editor-head"><h2>{editing ? 'Edit customer' : 'New customer'}</h2><button onClick={() => setEditing(undefined)}>Close</button></div><form onSubmit={save}><fieldset disabled={busy}>
      <label>Code<input required maxLength={32} value={draft.code} onChange={e => setDraft(old => ({ ...old, code: e.target.value }))} /></label>
      <label>Company name<input required maxLength={200} value={draft.companyName} onChange={e => setDraft(old => ({ ...old, companyName: e.target.value }))} /></label>
      <label>Contact name<input maxLength={120} value={draft.contactName ?? ''} onChange={e => setDraft(old => ({ ...old, contactName: e.target.value }))} /></label>
      <label>Email<input type="email" maxLength={254} value={draft.email ?? ''} onChange={e => setDraft(old => ({ ...old, email: e.target.value }))} /></label>
      <label>Phone<input maxLength={50} value={draft.phone ?? ''} onChange={e => setDraft(old => ({ ...old, phone: e.target.value }))} /></label>
      <label><input type="checkbox" checked={draft.isActive} onChange={e => setDraft(old => ({ ...old, isActive: e.target.checked }))} /> Active</label>
      <button className="primary-action" type="submit">{busy ? 'Saving…' : 'Save customer'}</button></fieldset></form></section>}
  </section>
}
