# Architecture — UretimERP

## Temel tercih: Modular Monolith
Tek deploy edilen ASP.NET Core API; içeride iş sınırlarına ayrılmış modüller. PostgreSQL tek instance, tercihen modül bazlı şema. Modüller arası bağımlılık, doğrudan veri tablolarını yazmak yerine application-level sözleşmeler üzerinden kurulur.

```mermaid
flowchart TB
  UI[React Web Client] --> API[ASP.NET Core HTTP API]
  API --> AUTH[Identity & Access]
  API --> CAT[Catalog]
  API --> SALES[Sales]
  API --> PUR[Procurement]
  API --> MFG[Manufacturing]
  API --> INV[Inventory]
  API --> REP[Reporting]
  CAT --> DB[(PostgreSQL)]
  AUTH --> DB
  SALES --> DB
  PUR --> DB
  MFG --> DB
  INV --> DB
  REP --> DB
```

## Sınırlandırılmış modüller
| Modül | Sorumluluk | Sahip olduğu veriler |
| --- | --- | --- |
| Identity | kullanıcı, oturum, roller, haklar | users, roles, grants |
| Catalog | ürünler, birimler, depolar, tedarikçi ana kayıtları | items, units, warehouses, suppliers, item-supplier links |
| Sales | müşteri, satış siparişi, tahsis ve sevkiyat | customers, orders, lines, allocations, events |
| Procurement | tedarik siparişi ve mal kabul | orders, lines, events |
| Manufacturing | BOM sürümü, operasyon, üretim emri | bom revisions, work orders, completions |
| Inventory | stok ledger, rezervasyon, transfer | stock entries, reservations |
| Reporting | modül verilerinden salt okunur panel, sayfalı rapor ve CSV | yeni tablo yok; mevcut tabloları yalnız okur |
| Audit | iş aksiyonları ve aktör kayıtları | audit entries |

## İşlem (transaction) sınırları
- Stok hareketlerinin doğrulanması, kayıt edilmesi ve ilgili stok bakiyesinin güncellenmesi **tek veritabanı transaction** içerisinde olmalı.
- Üretim emrine bağlı sarf, uygun sınırda stoğun düşülmesi ile birlikte atomik olmalı.
- Eğer ileride modül/işlemler ayrılarak farklı servisler oluşursa Outbox ve asenkron olay yönetimini **o aşamada** değerlendireceğiz.
- Bir modül başka modülün iş verisini doğrudan güncellememeli; uygulama katmanından açık bir talep göndermeli.

## Sağlamlık ve güvenlik
- Inventory eşzamanlı yazmaları için transaction-scoped idempotency ve sıralı ürün/depo advisory lock kullanılır; stok kuralları kilit altında denetlenir.
- İşlemleri tekrar gönderme (idempotency), üretim ve stok mutasyonlarında yer alacak.
- Backend'te RBAC, endpoint bazında açık politika ve audit izleri.
- Hassas config çevresel değişkenlerde; test/demo verisi tamamen sentetik.
- Local geliştirme için CORS/CSRF riskleri belgelenecek, authentication modeli M1 ADR ile kararlaştırılacak.

## Mimari evrim politikası
Önce tek uygulama + ayrışmış modüller. Gerektiğinde telemetry, cache veya queue eklenir. Karmaşıklık, öğrenmeyi sağlamak için değil, çözülen teknik ihtiyaca dayanmak zorunda.

## Milestone M1 planlanan dizinler
```text
backend/
  UretimERP.slnx
  src/
    UretimERP.Api/
    UretimERP.Modules.Identity/
    UretimERP.Modules.Catalog/
    UretimERP.BuildingBlocks/
  tests/
    UretimERP.UnitTests/
    UretimERP.IntegrationTests/
frontend/
  src/
  tests/
docker-compose.yml
```
Bu dizinler M1'de oluşturuldu. Identity modülü EF Core/ASP.NET Identity tablolarını `identity` şemasında tutar. Catalog M2'ye kadar boş sınırdır. M1 oturum/CSRF kararı için [ADR-0004](decisions/0004-m1-cookie-auth.md) geçerlidir.

M2'de Catalog kendi `CatalogDbContext` ve `catalog` şemasını kullanır. API yalnızca modülü kaydeder ve endpointlerini map eder; Catalog, Identity tablolarına veya daha sonraki modül tablolarına doğrudan bağımlı değildir. Tedarikçi ana kayıtlarının M2 sahipliği ve stok verisinin henüz oluşturulmaması [ADR-0005](decisions/0005-m2-catalog-master-data.md) ile belgelidir.

M3'te Manufacturing kendi `BomDbContext` ve `manufacturing` şemasına sahiptir. Catalog ürün/birim verisini yalnızca `ICatalogLookup` okuma sözleşmesiyle sağlar; Manufacturing Catalog tablolarına yazmaz. İlişkisel bütünlük için migration'da katalog ürün/birimlerine restrictive foreign key ve kullanımda temel birim/tür değişimini engelleyen trigger bulunur. Sürüm kilitleme, release transaction'ı ve alt reçete kararları [ADR-0006](decisions/0006-m3-bom-hierarchy-and-release.md) ile açıklanır.

M4'te Inventory kendi `InventoryDbContext` ve `inventory` şemasına sahiptir. Catalog'dan yalnız `ICatalogLookup` aracılığıyla ürün, birim ve depo okur; Catalog tablolarına yazmaz. Migration'da Catalog foreign key'leri, ledger değişmezlik trigger'ları ve stok geçmişi olan ürünün temel birimini koruyan trigger vardır. `Balances` projeksiyonu, `Entries` defteri ve rezervasyon olayları tek transaction içinde güncellenir. Kilit, mutabakat, rezervasyon ve idempotency kararları [ADR-0007](decisions/0007-m4-inventory-ledger-and-concurrency.md) ile açıklanır.

M5'te Production Orders ayrı `ProductionOrderDbContext` ve `production` şemasına sahiptir. Manufacturing'den Released BOM okur, doğrudan bileşenleri snapshot olarak saklar ve Inventory uygulama sözleşmeleri aracılığıyla rezervasyon/tüketim/mamul girişini yapar. İki DbContext aynı PostgreSQL bağlantısı ve transaction'ını paylaşır; emir, rezervasyon, ledger ve bakiye birlikte commit edilir. Emir/idempotency advisory lock'ları ve sıralı stok kilitleri eşzamanlılığı yönetir. [ADR-0008](decisions/0008-m5-production-orders-and-atomic-posting.md) kapsamı ve kısmi çıktı sınırını açıklar.

M6'da Procurement ve Sales ayrı `ProcurementDbContext`/`SalesDbContext` ve `procurement`/`sales` şemalarına sahiptir. Catalog verisini okuma sözleşmesiyle kullanırlar; stok yazmaları Inventory uygulama sözleşmelerinden geçer. Sipariş DbContext'i Inventory DbContext'inin açtığı PostgreSQL bağlantısı ve transaction'ına katılır. Mal kabul veya sevkiyatın bütün stok hareketleri ve sipariş olayları birlikte commit edilir. Sipariş/anahtar advisory lock'ları ve Inventory'nin sıralı bakiye kilitleri eşzamanlılığı yönetir. Ayrıntılar [ADR-0009](decisions/0009-m6-procurement-sales.md) içindedir.

M7 Planning kendi `PlanningDbContext` ve `planning` şemasını kullanır. Catalog, Manufacturing/BOM, Inventory, Sales, Procurement ve Production Orders verilerini salt okunur, açık scalar snapshot sözleşmeleriyle alır. Tüm DbContext sorguları ve yeni plan kayıtları aynı PostgreSQL `REPEATABLE READ` transaction'ında yürür; kaynak modüllerde mutasyon yapmaz. Kaynak görüntüsü JSON ve SHA-256 hash ile, günlük bucket/öneri/uyarı/pegging satırları da sorgulanabilir tablolarda saklanır. Planlama geçmişi trigger ile değişmezdir. [ADR-0010](decisions/0010-m7-planning-netting-and-snapshot.md) netleştirme ve tarih kararlarını açıklar.

M8 Reporting mevcut modül DbContext'lerinden `AsNoTracking` sorgularıyla veri okur; yeni şema veya yazma sözleşmesi yoktur. Filtreler ve sayfalama PostgreSQL sorgularında uygulanır, CSV 500 satırlık sayfalarla üretilir. API .NET meter'larıyla HTTP, EF sorgusu ve MRP aşama sürelerini verir; loglar normalize rota ile correlation ID taşır. [ADR-0011](decisions/0011-m8-reporting-read-model.md) ve [ADR-0012](decisions/0012-m8-audit-and-telemetry.md) ayrıntıları açıklar.

M8C CI tanımı `.github/workflows/ci.yml` içinde PostgreSQL service container'a karşı aynı izole entegrasyon testlerini çalıştırır; testler kendi veritabanlarını oluşturup siler. Yerel `npm ci`, audit, lint, build ve component testleri ile .NET restore/build/test doğrulandı. [GitHub Actions `main` koşusu](https://github.com/rmznacr/UretimERP/actions/runs/40025304977) backend, frontend ve belge işlerinde geçti; 20 PostgreSQL entegrasyon testinin atlanmadığı logda doğrulandı. Sürüm etiketi ve uygulama yayını ayrı operatör kararıdır.
