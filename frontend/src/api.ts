export type Session = { email: string; roles: string[] }

async function readError(response: Response): Promise<string> {
  const body = await response.json().catch(() => null) as { title?: string; errors?: Record<string, string[]> } | null
  const firstError = body?.errors && Object.values(body.errors).flat()[0]
  return firstError ?? body?.title ?? `Request failed (${response.status})`
}

export async function currentSession(): Promise<Session | null> {
  const response = await fetch('/api/auth/me', { credentials: 'same-origin' })
  if (response.status === 401) return null
  if (!response.ok) throw new Error(await readError(response))
  return response.json() as Promise<Session>
}

async function csrfToken(): Promise<string> {
  const response = await fetch('/api/auth/csrf', { credentials: 'same-origin' })
  if (!response.ok) throw new Error(await readError(response))
  const body = await response.json() as { token: string }
  return body.token
}

export async function login(email: string, password: string): Promise<void> {
  const response = await fetch('/api/auth/login', { method: 'POST', credentials: 'same-origin', headers: { 'Content-Type': 'application/json', 'X-CSRF-TOKEN': await csrfToken() }, body: JSON.stringify({ email, password }) })
  if (!response.ok) throw new Error(await readError(response))
}

export async function logout(): Promise<void> {
  const response = await fetch('/api/auth/logout', { method: 'POST', credentials: 'same-origin', headers: { 'X-CSRF-TOKEN': await csrfToken() } })
  if (!response.ok) throw new Error(await readError(response))
}

export type CatalogResource = 'items' | 'units' | 'warehouses' | 'suppliers'
export type CatalogRecord = {
  id: string
  isActive: boolean
  sku?: string
  code?: string
  name?: string
  description?: string | null
  kind?: string
  baseUnitId?: string
  baseUnitCode?: string
  supplierIds?: string[]
  symbol?: string
  companyName?: string
  contactName?: string | null
  email?: string | null
  phone?: string | null
}
export type PageResult<T> = { items: T[]; total: number; page: number; pageSize: number }

export async function catalogList(resource: CatalogResource, query: URLSearchParams): Promise<PageResult<CatalogRecord>> {
  const response = await fetch(`/api/catalog/${resource}?${query}`, { credentials: 'same-origin' })
  if (!response.ok) throw new Error(await readError(response))
  return response.json() as Promise<PageResult<CatalogRecord>>
}

export async function catalogGet(resource: CatalogResource, id: string): Promise<CatalogRecord> {
  const response = await fetch(`/api/catalog/${resource}/${encodeURIComponent(id)}`, { credentials: 'same-origin' })
  if (!response.ok) throw new Error(await readError(response))
  return response.json() as Promise<CatalogRecord>
}

export async function catalogSave(resource: CatalogResource, id: string | null, payload: object): Promise<CatalogRecord> {
  const path = `/api/catalog/${resource}${id ? `/${encodeURIComponent(id)}` : ''}`
  const response = await fetch(path, {
    method: id ? 'PUT' : 'POST', credentials: 'same-origin',
    headers: { 'Content-Type': 'application/json', 'X-CSRF-TOKEN': await csrfToken() },
    body: JSON.stringify(payload),
  })
  if (!response.ok) throw new Error(await readError(response))
  return response.json() as Promise<CatalogRecord>
}

export type BomStatus = 'Draft' | 'Released' | 'Archived'
export type BomLine = { id: string; position: number; componentItemId: string; componentSku: string; quantity: string; unitId: string; unitCode: string; childBomId: string | null }
export type Bom = { id: string; productId: string; productSku: string; code: string; version: number; baseQuantity: string;
  baseUnitId: string; baseUnitCode: string; status: BomStatus; isDefault: boolean; revision: number;
  createdAtUtc: string; updatedAtUtc: string; lines: BomLine[] }
export type BomTree = { bomId: string; productId: string; productSku: string; version: number; quantity: string;
  unitId: string; unitCode: string; lines: { componentItemId: string; componentSku: string; quantity: string;
    unitId: string; unitCode: string; child: BomTree | null }[] }
export type BomCalculation = { tree: BomTree; materials: { itemId: string; sku: string; quantity: string; unitId: string; unitCode: string }[] }

export async function bomList(query: URLSearchParams): Promise<PageResult<Bom>> {
  const response = await fetch(`/api/boms/?${query}`, { credentials: 'same-origin' })
  if (!response.ok) throw new Error(await readError(response))
  return response.json() as Promise<PageResult<Bom>>
}

export async function bomGet(id: string): Promise<Bom> {
  const response = await fetch(`/api/boms/${encodeURIComponent(id)}`, { credentials: 'same-origin' })
  if (!response.ok) throw new Error(await readError(response))
  return response.json() as Promise<Bom>
}

export async function bomWrite(path: string, payload: object, method: 'POST' | 'PUT' = 'POST'): Promise<Bom> {
  const response = await fetch(`/api/boms${path}`, { method, credentials: 'same-origin',
    headers: { 'Content-Type': 'application/json', 'X-CSRF-TOKEN': await csrfToken() }, body: JSON.stringify(payload) })
  if (!response.ok) throw new Error(await readError(response))
  return response.json() as Promise<Bom>
}

export async function bomCalculate(id: string, quantity: string): Promise<BomCalculation> {
  const response = await fetch(`/api/boms/${encodeURIComponent(id)}/calculation?quantity=${encodeURIComponent(quantity)}`, { credentials: 'same-origin' })
  if (!response.ok) throw new Error(await readError(response))
  return response.json() as Promise<BomCalculation>
}

export type InventoryBalance = { itemId: string; sku: string; warehouseId: string; warehouseCode: string; unitId: string; unitCode: string; onHand: string; reserved: string; available: string }
export type InventoryEntry = { id: string; operationId: string; operationReference: string; sku: string; warehouseCode: string; unitCode: string; kind: string; quantityDelta: string; occurredAtUtc: string; reason: string | null; sourceReference: string | null }
export type InventoryReservation = { id: string; itemId: string; sku: string; warehouseId: string; warehouseCode: string; unitId: string; unitCode: string; quantity: string; remaining: string; status: string; sourceReference: string | null }
export type InventoryOperation = { id: string; idempotencyKey: string; kind: string; entries: InventoryEntry[]; balances: InventoryBalance[]; reservation: InventoryReservation | null }

export async function inventoryList<T>(resource: 'balances' | 'entries' | 'reservations', query: URLSearchParams): Promise<PageResult<T>> {
  const response = await fetch(`/api/inventory/${resource}?${query}`, { credentials: 'same-origin' })
  if (!response.ok) throw new Error(await readError(response))
  return response.json() as Promise<PageResult<T>>
}

export async function inventoryPost(path: string, payload: object): Promise<InventoryOperation> {
  const response = await fetch(`/api/inventory/${path}`, { method: 'POST', credentials: 'same-origin',
    headers: { 'Content-Type': 'application/json', 'X-CSRF-TOKEN': await csrfToken() }, body: JSON.stringify(payload) })
  if (!response.ok) throw new Error(await readError(response))
  return response.json() as Promise<InventoryOperation>
}

export type ProductionStatus = 'Draft' | 'Released' | 'InProgress' | 'Completed' | 'Cancelled'
export type ProductionOrder = { id: string; number: string; productId: string; productSku: string; productUnitCode: string;
  bomId: string; bomCode: string; bomVersion: number; bomBaseQuantity: string; plannedQuantity: string;
  producedQuantity: string; remainingQuantity: string; sourceWarehouseId: string; sourceWarehouseCode: string;
  targetWarehouseId: string; targetWarehouseCode: string; plannedStartUtc: string | null; plannedEndUtc: string | null;
  actualStartUtc: string | null; actualEndUtc: string | null; status: ProductionStatus; description: string | null;
  materials: { position: number; itemId: string; sku: string; unitCode: string; quantityPerBom: string }[];
  requirements: { itemId: string; sku: string; unitCode: string; requiredQuantity: string; availableQuantity: string; sufficient: boolean; reservationId: string | null }[];
  events: { id: string; kind: string; occurredAtUtc: string; outputQuantity: string | null; inventoryOperationIds: string[] }[] }

export async function productionList(query: URLSearchParams): Promise<PageResult<ProductionOrder>> {
  const response = await fetch(`/api/production-orders/?${query}`, { credentials: 'same-origin' })
  if (!response.ok) throw new Error(await readError(response))
  return response.json() as Promise<PageResult<ProductionOrder>>
}

export async function productionGet(id: string): Promise<ProductionOrder> {
  const response = await fetch(`/api/production-orders/${encodeURIComponent(id)}`, { credentials: 'same-origin' })
  if (!response.ok) throw new Error(await readError(response))
  return response.json() as Promise<ProductionOrder>
}

export async function productionPost(path: string, payload: object): Promise<ProductionOrder> {
  const response = await fetch(`/api/production-orders${path}`, { method: 'POST', credentials: 'same-origin',
    headers: { 'Content-Type': 'application/json', 'X-CSRF-TOKEN': await csrfToken() }, body: JSON.stringify(payload) })
  if (!response.ok) throw new Error(await readError(response))
  return response.json() as Promise<ProductionOrder>
}

export type PurchaseStatus = 'Draft' | 'Confirmed' | 'PartiallyReceived' | 'Received' | 'Cancelled'
export type PurchaseOrder = { id: string; number: string; supplierId: string; supplierCode: string; supplierName: string;
  orderDate: string; expectedDate: string | null; warehouseId: string; warehouseCode: string; currency: string;
  totalAmount: string; status: PurchaseStatus; description: string | null;
  lines: { id: string; position: number; itemId: string; sku: string; unitId: string; unitCode: string;
    quantity: string; receivedQuantity: string; remainingQuantity: string; unitPrice: string; lineTotal: string }[];
  events: { id: string; kind: string; occurredAtUtc: string; receiptReference: string | null; inventoryOperationIds: string[] }[] }

export async function purchaseList(query: URLSearchParams): Promise<PageResult<PurchaseOrder>> {
  const response = await fetch(`/api/purchase-orders/?${query}`, { credentials: 'same-origin' })
  if (!response.ok) throw new Error(await readError(response))
  return response.json() as Promise<PageResult<PurchaseOrder>>
}
export async function purchaseGet(id: string): Promise<PurchaseOrder> {
  const response = await fetch(`/api/purchase-orders/${encodeURIComponent(id)}`, { credentials: 'same-origin' })
  if (!response.ok) throw new Error(await readError(response))
  return response.json() as Promise<PurchaseOrder>
}
export async function purchasePost(path: string, payload: object): Promise<PurchaseOrder> {
  const response = await fetch(`/api/purchase-orders${path}`, { method: 'POST', credentials: 'same-origin',
    headers: { 'Content-Type': 'application/json', 'X-CSRF-TOKEN': await csrfToken() }, body: JSON.stringify(payload) })
  if (!response.ok) throw new Error(await readError(response))
  return response.json() as Promise<PurchaseOrder>
}

export type Customer = { id: string; code: string; companyName: string; contactName: string | null;
  email: string | null; phone: string | null; isActive: boolean }
export type SalesStatus = 'Draft' | 'Confirmed' | 'PartiallyShipped' | 'Shipped' | 'Cancelled'
export type SalesOrder = { id: string; number: string; customerId: string; customerCode: string; customerName: string;
  orderDate: string; expectedDate: string | null; warehouseId: string; warehouseCode: string; currency: string;
  totalAmount: string; status: SalesStatus; description: string | null;
  lines: { id: string; position: number; itemId: string; sku: string; unitId: string; unitCode: string;
    quantity: string; allocatedQuantity: string; shippedQuantity: string; openDemand: string; remainingQuantity: string;
    unitPrice: string; lineTotal: string; allocations: { id: string; inventoryReservationId: string; quantity: string; consumedQuantity: string; released: boolean }[] }[];
  events: { id: string; kind: string; occurredAtUtc: string; shipmentReference: string | null; inventoryOperationIds: string[] }[] }

export async function customerList(query: URLSearchParams): Promise<PageResult<Customer>> {
  const response = await fetch(`/api/customers/?${query}`, { credentials: 'same-origin' })
  if (!response.ok) throw new Error(await readError(response))
  return response.json() as Promise<PageResult<Customer>>
}
export async function customerSave(id: string | null, payload: object): Promise<Customer> {
  const response = await fetch(`/api/customers/${id ?? ''}`, { method: id ? 'PUT' : 'POST', credentials: 'same-origin',
    headers: { 'Content-Type': 'application/json', 'X-CSRF-TOKEN': await csrfToken() }, body: JSON.stringify(payload) })
  if (!response.ok) throw new Error(await readError(response))
  return response.json() as Promise<Customer>
}
export async function salesList(query: URLSearchParams): Promise<PageResult<SalesOrder>> {
  const response = await fetch(`/api/sales-orders/?${query}`, { credentials: 'same-origin' })
  if (!response.ok) throw new Error(await readError(response))
  return response.json() as Promise<PageResult<SalesOrder>>
}
export async function salesGet(id: string): Promise<SalesOrder> {
  const response = await fetch(`/api/sales-orders/${encodeURIComponent(id)}`, { credentials: 'same-origin' })
  if (!response.ok) throw new Error(await readError(response))
  return response.json() as Promise<SalesOrder>
}
export async function salesPost(path: string, payload: object): Promise<SalesOrder> {
  const response = await fetch(`/api/sales-orders${path}`, { method: 'POST', credentials: 'same-origin',
    headers: { 'Content-Type': 'application/json', 'X-CSRF-TOKEN': await csrfToken() }, body: JSON.stringify(payload) })
  if (!response.ok) throw new Error(await readError(response))
  return response.json() as Promise<SalesOrder>
}

export type PlanningRun = { id: string; startDate: string; endDate: string; poolWarehouses: boolean;
  algorithmVersion: string; sourceHash: string; actorUserId: string; createdAtUtc: string;
  bucketCount: number; recommendationCount: number; warningCount: number }
export type PlanningPolicy = { itemId: string; purchaseLeadDays: number | null; productionLeadDays: number | null;
  preferredSupplierId: string | null; updatedAtUtc: string }
export type PlanningBucket = { itemId: string; sku: string; warehouseId: string; warehouseCode: string;
  unitCode: string; date: string; grossRequirements: string; coveredByReservations: string;
  availableInventory: string; scheduledReceipts: string; netRequirements: string;
  plannedOrderReceipts: string; plannedOrderReleases: string; projectedAvailable: string }
export type PlanningRecommendation = { id: string; kind: 'Purchase' | 'Production'; itemId: string; sku: string;
  warehouseId: string; warehouseCode: string; unitCode: string; quantity: string; needDate: string;
  releaseDate: string; bomCode: string | null; bomVersion: number | null; supplierCode: string | null;
  reason: string; pegging: { sourceType: string; reference: string; sourceId: string | null;
    quantity: string; path: string }[] }
export type PlanningWarning = { code: string; message: string; itemId: string | null;
  sourceId: string | null; date: string | null }

export async function planningList<T>(path: string, query = new URLSearchParams()): Promise<PageResult<T>> {
  const response = await fetch(`/api/planning${path}?${query}`, { credentials: 'same-origin' })
  if (!response.ok) throw new Error(await readError(response))
  return response.json() as Promise<PageResult<T>>
}
export async function planningGet<T>(path: string): Promise<T> {
  const response = await fetch(`/api/planning${path}`, { credentials: 'same-origin' })
  if (!response.ok) throw new Error(await readError(response))
  return response.json() as Promise<T>
}
export async function planningWrite<T>(path: string, payload: object, method: 'POST' | 'PUT'): Promise<T> {
  const response = await fetch(`/api/planning${path}`, { method, credentials: 'same-origin',
    headers: { 'Content-Type': 'application/json', 'X-CSRF-TOKEN': await csrfToken() }, body: JSON.stringify(payload) })
  if (!response.ok) throw new Error(await readError(response))
  return response.json() as Promise<T>
}
