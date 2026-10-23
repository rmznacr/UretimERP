import { useEffect, useState, type FormEvent } from 'react'
import { currentSession, login, logout, type Session } from './api'
import CatalogPage from './CatalogPage'
import BomPage from './BomPage'
import InventoryPage from './InventoryPage'
import ProductionOrdersPage from './ProductionOrdersPage'
import ProcurementPage from './ProcurementPage'
import CustomersPage from './CustomersPage'
import SalesOrdersPage from './SalesOrdersPage'
import PlanningPage from './PlanningPage'
import DashboardPage from './DashboardPage'
import './style.css'

const modules = ['Overview', 'Products', 'Units', 'Warehouses', 'Suppliers', 'Customers', 'Bills of Materials', 'Production Orders', 'Purchase Orders', 'Sales Orders', 'Inventory', 'Planning', 'Audit']
const resources = { Products: 'items', Units: 'units', Warehouses: 'warehouses', Suppliers: 'suppliers' } as const

export default function App() {
  const [session, setSession] = useState<Session | null>(null)
  const [loading, setLoading] = useState(true)
  const [page, setPage] = useState('Overview')
  const [email, setEmail] = useState('')
  const [password, setPassword] = useState('')
  const [error, setError] = useState('')
  const [busy, setBusy] = useState(false)

  useEffect(() => { currentSession().then(setSession).catch((e: Error) => setError(e.message)).finally(() => setLoading(false)) }, [])

  async function submit(event: FormEvent) {
    event.preventDefault()
    setError('')
    setBusy(true)
    try { await login(email, password); setSession(await currentSession()); setPassword('') }
    catch (e) { setError(e instanceof Error ? e.message : 'Sign in failed.') }
    finally { setBusy(false) }
  }

  async function signOut() {
    setError('')
    try { await logout(); setSession(null); setPage('Overview') }
    catch (e) { setError(e instanceof Error ? e.message : 'Sign out failed.') }
  }

  if (loading) return <div className="loading">Checking session…</div>
  if (!session) return <main className="sign-in"><div className="brand"><span className="brand-mark">U</span><span>UretimERP</span></div><section className="login-card"><p className="eyebrow">WORKSPACE ACCESS</p><h1>Welcome back</h1><p className="muted">Sign in to your manufacturing workspace.</p><form onSubmit={submit}><label>Email address<input type="email" autoComplete="username" required value={email} onChange={e => setEmail(e.target.value)} /></label><label>Password<input type="password" autoComplete="current-password" required value={password} onChange={e => setPassword(e.target.value)} /></label>{error && <p role="alert" className="error">{error}</p>}<button disabled={busy} type="submit">{busy ? 'Signing in…' : 'Sign in'}</button></form></section><p className="footnote">Milestone 7 · Material Requirements Planning</p></main>

  const resource = resources[page as keyof typeof resources]
  return <div className="workspace">
    <aside className="sidebar"><div className="brand"><span className="brand-mark">U</span><span>UretimERP</span></div>
      <p className="nav-label">WORKSPACE</p><nav aria-label="Modules">{modules.map(module =>
        <button key={module} className={page === module ? 'nav-item selected' : 'nav-item'} onClick={() => setPage(module)}>{module}</button>)}</nav>
      <div className="sidebar-bottom"><div className="avatar">{session.email.charAt(0).toUpperCase()}</div>
        <div className="account"><strong>{session.email}</strong><span>{session.roles.join(', ')}</span></div></div></aside>
    <main className="content"><header><span>Workspace / {page}</span><button className="sign-out" onClick={signOut}>Sign out</button></header>
      <div className="content-inner">{page === 'Overview' ? <DashboardPage /> : resource ? <CatalogPage key={resource} resource={resource} canWrite={session.roles.includes('Admin')} /> : page === 'Customers' ? <CustomersPage canWrite={session.roles.includes('Admin')} /> : page === 'Bills of Materials' ? <BomPage canWrite={session.roles.includes('Admin')} /> : page === 'Production Orders' ? <ProductionOrdersPage canWrite={session.roles.includes('Admin')} /> : page === 'Purchase Orders' ? <ProcurementPage canWrite={session.roles.includes('Admin')} /> : page === 'Sales Orders' ? <SalesOrdersPage canWrite={session.roles.includes('Admin')} /> : page === 'Inventory' ? <InventoryPage canWrite={session.roles.includes('Admin')} /> : page === 'Planning' ? <PlanningPage canWrite={session.roles.includes('Admin')} /> : <>
        <p className="eyebrow">{page === 'Overview' ? 'WORKSPACE' : 'PLANNED MODULE'}</p><h1>{page}</h1>
        <section className="empty-state"><div className="empty-icon">◇</div>
          <h2>{page === 'Overview' ? 'Your workspace is ready' : `${page} is not implemented yet`}</h2>
          <p>{page === 'Overview' ? 'Use the navigation to manage catalog records and Bills of Materials.' : 'This module is planned for a later milestone. No business data is available yet.'}</p>
        </section></>}{error && <p role="alert" className="error">{error}</p>}</div></main>
  </div>
}
