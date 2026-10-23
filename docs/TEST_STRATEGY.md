# Test stratejisi

## Katmanlar
1. **Domain unit tests**: BOM miktar, durum geçişi, izin ve hesaplama kuralları.
2. **Application tests**: use case, validasyon, sonuç kodları ve yetkiler.
3. **Integration tests**: gerçek PostgreSQL, EF migrations, transaction, concurrency, idempotency (test DB izolasyonu).
4. **API contract tests**: hata cevapları, endpoint policy, validasyon ve paginasyon.
5. **Frontend tests**: kritik formlar ve hata senaryoları; E2E kullanıcı akışları.

## Öncelikli olumsuz senaryolar
- Stok 10 birimken iki iş emri aynı anda 8'er birim rezervasyon istiyor: toplam 16 olamaz.
- Aynı mal kabulü isteği tekrar gönderiliyor: tek stok kaydı oluşmalı.
- BOM sürüm 1 ile üretim emri açıldıktan sonra sürüm 2 yayımlanıyor: önceki emir sürüm 1'i kullanır.
- Released BOM'a satır ekleme veya miktar değiştirme reddedilir.
- Yanlış roldeki kullanıcı stok fişi onaylayamaz.
- Üretim sarfı kaydedilirken veritabanı hatası meydana gelirse işlemin kısmi etkisi kalmaz.
- M5'te sıfır çıktıdan sonra iptal rezervasyonları serbest bırakır; kısmi üretim sonrası iptal reddedilir.
- Negatif/0/taşan sayılar ve SKU kopyaları reddedilir.

## Kanıt beklentisi
Milestone raporunda gerçek komutlar, exit code ve başarısız testler yer almalı. Doküman testleri hiçbir zaman uygulama testleriymiş gibi sunulmamalı.

## Başlangıç M0 kontrolleri
```bash
python scripts/validate_docs.py
python -m unittest discover -s tests/spec -p 'test_*.py'
```

## M1 uygulama komutları
```bash
dotnet test backend/UretimERP.slnx
npm --prefix frontend run lint
npm --prefix frontend run build
npm --prefix frontend run test
```

`URETIMERP_TEST_POSTGRES` izole test veritabanına ayarlanmazsa xUnit PostgreSQL entegrasyon testini skip olarak bildirir. CI geçici PostgreSQL servisiyle bu testi çalıştırır. Birim testi DB gerektirmez.

## M2 katalog doğrulaması

- Kod/SKU normalizasyonu, metin/e-posta doğrulaması ve sayfalama sınırları birim testleriyle kontrol edilir.
- Gerçek PostgreSQL entegrasyon testi migration, benzersiz kod/SKU, birim ve tedarikçi referansları, çoklu tedarikçi bağı, filtreleme/sayfalama, aktiflik, Admin/Viewer yetkisi ve CSRF davranışını kapsar.
- React testleri Viewer listeleme/detay, Admin kayıt oluşturma, doğrulama ve sunucu hata durumunu kapsar. Testlerin kullandığı frontend yanıtları yalnızca test fixture'ıdır; çalışan uygulama Catalog API'sini kullanır.

## M3 BOM doğrulaması

- Birim testleri miktar sınırını ve tam `decimal` ölçeklemeyi kontrol eder.
- İzole PostgreSQL entegrasyon testleri Draft düzenleme/revision çakışması, Released değişmezliği, kopya versiyon, geçersiz bileşen/miktar, açık alt versiyon referansı, ürün döngüsü, çok seviyeli yaprak toplamı, Admin/Viewer ve CSRF kurallarını kapsar.
- İki eşzamanlı varsayılan release isteklerinin yalnızca birinin başarılı olması ve veritabanında tek varsayılan Released satır kalması doğrulanır.
- React component testleri Viewer salt okunur BOM görüntüleme ile Admin oluşturma/yayınlama/hesaplama akışını ve CSRF başlığını kontrol eder. Tarayıcı testleri ayrıca raporlanır; component testleri gerçek tarayıcı kontrolü olarak sunulmaz.

## M4 Inventory doğrulaması

- Birim testleri miktar hassasiyeti, idempotency anahtarı ve ayrılmış stokun korunmasını kapsar.
- Gerçek PostgreSQL entegrasyon testleri giriş/çıkış, yetersiz stok, rezervasyon yaratma/serbest bırakma/tüketme, ters kayıt, transfer rollback, iki eşzamanlı çıkışın yalnız birinin başarılı olması, aynı anahtarın tekrarında tek kayıt, farklı payload conflict, ledger-bakiye tutarlılığı, DB append-only trigger'ı ve Admin/Viewer/CSRF davranışını kapsar.
- Frontend testleri Viewer salt okunur bakiye ve Admin CSRF'li giriş ekranını kapsar. Tarayıcıda izole test DB üzerinde gerçek giriş, rezervasyon ve çıkış ayrıca doğrulanır.

## M5 Production Orders doğrulaması

- Birim testleri iş emri numarası, pozitif miktar ve altı ondalık kümülatif BOM ölçekleme kurallarını kapsar.
- İzole gerçek PostgreSQL testleri Released BOM şartını, BOM snapshot'ını, yetersiz stokta tüm rezervasyonların rollback'ini, tekrar release/output isteklerini, sıralı kısmi üretimi, eşzamanlı sonuç çakışmasını, stok ledger/bakiye mutabakatını, hedef depo hatasında atomik rollback'i, iptal ve Admin/Viewer/CSRF davranışını kapsar.
- Frontend testleri Viewer okuma ve Admin CSRF/idempotent tekrar deneme akışını kapsar. Tarayıcı doğrulaması, component testinden ayrı raporlanır.

## M6 Procurement ve Sales doğrulaması

- M6A kapısı: Procurement migration, birim ve gerçek PostgreSQL testleri geçtikten sonra Sales geliştirmesi başlatılır.
- Procurement testleri tedarikçi/ürün doğrulaması, kısmi/tam kabul, aşım reddi, tekrar istek, atomik çok satırlı rollback, eşzamanlı kabul, ledger mutabakatı, Admin/Viewer ve CSRF davranışını kapsar.
- Sales testleri müşteri kodu, stoksuz talep, kısmi tahsis, yetersiz stok, siparişe özgü rezervasyon, kısmi/tam sevkiyat, idempotency, eşzamanlı sevkiyat, iptal/serbest bırakma ve ikinci stok işleminde atomik rollback'i kapsar.
- Tarayıcıda gerçek API ve izole PostgreSQL ile bir mal kabul ve bir sevkiyat ayrı doğrulanır. Frontend fixture testleri gerçek veritabanı kanıtı olarak sayılmaz.

## M7 Planning doğrulaması

- Birim testleri serbest stok ve satış tahsisinin çift sayılmamasını, üretim rezervasyonunun malzeme talebini ikinci kez açmamasını, tarihli satın alma girişini, çok seviyeli BOM/yarı mamul stok netleştirmesini, ortak ham madde pegging'ini, depo izolasyonunu ve eksik/geçersiz kaynaklarda güvenli davranışı kapsar.
- Gerçek PostgreSQL entegrasyon testleri her koşuda ayrı geçici veritabanı açar; migration'ları uygular; Admin/Viewer/CSRF, kaynak snapshot hash'i, deterministik iş değerleri, değişmez plan trigger'ı, geçmişin kaynak değişiminden sonra korunması, tarihli receipt ve sonuç sayfalamasını kontrol eder. İkinci test gerçek Sales allocation ve açık Production Order malzeme rezervasyonunu birlikte netler, çift sayılmadıklarını günlük bucket'larda doğrular. Geçici veritabanı test sonunda kaldırılır. M1–M6 entegrasyon regresyonları ana izole `uretimerp_m7_test` veritabanında çalışır; geliştirme veritabanı kullanılmaz.
- React component testleri Viewer'ın talep kaynağını okuyup yazma denetimlerini görmemesini ve Admin'in CSRF başlıklı plan/politika yazmasını doğrular. Build ve lint ayrıca çalıştırılır. Sentetik yüzlerce ürünlü motor süresi ayrı ölçülür; hedef süre tanımlı olmadığından performans için keyfî geçme eşiği yoktur.
