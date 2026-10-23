# Yol haritası ve teslim koşulları

Bu liste takvim taahhüdü değildir. Milestone yalnızca çalışan, test edilmiş bir dikey iş akışı ile kapatılır.

| ID | Durum | Teslimat | Geçme kriteri |
| --- | --- | --- | --- |
| M0 | Done (docs only) | GitHub hazırlığı, ürün kapsamı, ADR, demo fixture, kalite kontrol | Belgeler ve planlama testleri geçer |
| M1 | Done (real PostgreSQL verification passed) | Çalışan API+React+PostgreSQL iskeleti, login, basit roller, CI | Local dev, gerçek login, build/test green, belgeli kurulum |
| M2 | Done (real PostgreSQL verification passed) | Ürün, birim, depo ve tedarikçi kayıtları | Yetkili oluşturma/listeleme/görüntüleme/güncelleme, veritabanı migration, doğrulama testleri |
| M3 | Done (real PostgreSQL verification passed) | BOM tasarımcısı, sürüm yaşam döngüsü ve çok seviyeli hesaplama | Released revizyon değişmez, döngü ve eşzamanlı release testleri geçer |
| M4 | Done (real PostgreSQL verification passed) | Stok hareketleri, depo transferi, rezervasyon | Eşzamanlı isteklerde negatife düşmeyen stok; tekrar deneme güvenliği |
| M5 | Done (real PostgreSQL and browser verification passed) | Üretim emri, malzeme sarfı, mamul teslim | Tam transaction, durum geçişi, sıfır çıktıda iptal ve rollback testleri |
| M6 | Done (real PostgreSQL and browser verification passed) | Satış ve satın alma süreçleri | Sipariş, mal kabulü, tahsis ve sevkiyat akışı |
| M7 | Done (real PostgreSQL verification passed) | MRP planlama | Günlük stok açığı, çok seviyeli BOM, satın alma/üretim önerileri ve kaynak izleri |
| M8 | Yerelde ve GitHub Actions'ta doğrulandı | Raporlar, audit, izleme, güvenlik ve demo release hazırlığı | Senaryo E2E, performans testi, risk raporu, CI; GitHub release henüz yok |

## Milestone başına zorunlu kontrol
- [ ] Hedef kapsam dışına çıkmadı, gereksinimler değiştiyse kayıt var
- [ ] Gerçek DB katmanı ve doğru migration kullanıldı
- [ ] Kritik mutasyonların yetki kontrolleri var
- [ ] Başarı, hata, tekrar deneme ve eşzamanlılık testleri uygun yerde var
- [ ] Backend build + test, frontend lint/build/test çalıştı (uygulama oluşunca)
- [ ] README/ilgili ADR ve API sözleşmeleri güncellendi
- [ ] Güvenlik gizlileri ve sentetik demo veri politikası korundu
- [ ] Eksikler ve sonraki aşamaya bırakılan işler belgelendi

## M1 checklist (2026-10-22)
- [x] Kapsam Identity ve altyapı ile sınırlı; Catalog yalnızca modül sınırı
- [x] PostgreSQL Identity migration ve bağlantı kontrolü eklendi
- [x] Login/logout için CSRF ve Admin rolü için API policy eklendi
- [x] xUnit birim ve PostgreSQL entegrasyon testleri yazıldı
- [x] Backend restore/build/test çalıştı; 1 birim ve 1 gerçek PostgreSQL entegrasyon testi geçti
- [x] Frontend `npm ci`, lint, build, test tamamlandı (2026-10-22; 2 component testi geçti)
- [x] README, ADR-0004, API sözleşmesi ve CI güncellendi
- [x] Sırlar yalnızca ortam değişkenlerinde; örnek veriler sentetik
- [x] İzole PostgreSQL test veritabanında migration, ilk Admin, login, Viewer/Admin yetkileri, CSRF, logout, health ve OpenAPI canlı olarak doğrulandı

M1 doğrulama notu (2026-10-22): `dotnet restore` ve `dotnet build --no-restore` exit 0 (0 uyarı, 0 hata). `dotnet test --no-build --no-restore` gerçek PostgreSQL 17 üzerinde 1 birim ve 1 entegrasyon testi geçti; skip yok. `npm ci`, `npm run lint`, `npm run build`, `npm run test` exit 0; 2 frontend testi geçti ve npm denetimi 0 güvenlik açığı bildirdi. `dotnet-ef migrations has-pending-model-changes` model farkı bulmadı; mevcut `20261022145257_InitialIdentity` migration'ı izole `uretimerp_test` veritabanına uygulandı. İlk açılışta 1 Admin ve Admin rol bağı doğrulandı. Canlı HTTP sonuçları: eksik/geçersiz CSRF 400, yanlış parola 401, doğru giriş 200, Admin erişimi 200, logout 204, health 200, OpenAPI 200; entegrasyon testinde Viewer Admin endpointinden 403 aldı. Ayrı `uretimerp` geliştirme veritabanında Identity tabloları ve test kullanıcısı oluşturulmadı. M0 belge doğrulaması ve 4 fixture testi geçti.

Bu makinede Docker Desktop/Engine kurulu olmadığından Compose başlatma doğrulanamadı. Gerçek testler, kullanıcı geçici dizinindeki PostgreSQL 17.11 Windows ZIP sunucusunda `127.0.0.1:55432` üzerinden çalıştı. Docker kurulup başlatıldığında belgelenen `docker compose up -d db` yolu ayrıca denenebilir; M1 uygulama ve gerçek DB test geçme kriteri karşılandı.

## M2 checklist (2026-10-22)

- [x] Kapsam ürün, birim, depo ve tedarikçi ana kayıtları ile sınırlı; stok/BOM işlemi eklenmedi
- [x] Catalog için ayrı `catalog` şeması, EF migration, benzersiz kod/SKU index ve ilişkisel FK kısıtları eklendi
- [x] Admin yazma + CSRF, Viewer okuma yetkileri gerçek API üzerinde doğrulandı
- [x] Liste/arama/filtre/sayfalama, detay, oluşturma, güncelleme ve aktif/pasif akışları eklendi
- [x] İki tedarikçili ürün ilişkisi, duplicate SKU, geçersiz veri ve FK olumsuz durumları gerçek PostgreSQL testinde doğrulandı
- [x] Backend restore/build/test geçti: 0 uyarı, 10 birim + 2 PostgreSQL entegrasyon testi, skip 0
- [x] Frontend `npm ci`, lint, build ve 5 component testi geçti
- [x] M1 login/CSRF/rol regresyon entegrasyon testi yeniden geçti
- [x] README, domain modeli, mimari, test stratejisi ve ADR-0005 güncellendi
- [x] Geliştirme veritabanı korunup ayrı `uretimerp_m2_test` veritabanı kullanıldı; sırlar repo içine yazılmadı

M2 doğrulama notu: `20261022165938_InitialCatalog` migration'ı test veritabanında uygulandı; EF modelinde bekleyen migration değişikliği yok. İlk Catalog entegrasyon koşusu JSON enum test istemcisi uyumsuzluğu nedeniyle başarısız oldu; enum sözleşmesi düzeltildi ve sonraki iki PostgreSQL koşusu tamamen geçti. PostgreSQL 17.11 geçici yerel sunucuda çalıştı; Docker Compose bu makinede Docker Desktop/Engine olmadığı için ayrıca doğrulanamadı.

## M3 checklist (2026-10-23)

- [x] Manufacturing/BOM modülü, `manufacturing` şeması, DTO ve Catalog okuma sözleşmesi eklendi
- [x] Draft/Released/Archived, yeni Draft versiyon, revision çakışması, default Released unique index ve release transaction kilidi uygulandı
- [x] Açık alt BOM ID referansı, ürün döngüsü engeli, çok seviyeli `decimal` malzeme toplamı ve uyumlu temel birim kuralı uygulandı
- [x] Katalog/BOM FK ve trigger bütünlüğü; Released/Archived satır değişmezliği doğrulandı
- [x] Admin yazma + CSRF, Viewer okuma API ve React ekranında kontrol edildi
- [x] Backend build 0 uyarı/0 hata; 14 birim ve 4 gerçek PostgreSQL entegrasyon testi geçti, skip 0
- [x] Frontend lint/build ve 7 component testi geçti
- [x] M1/M2 regresyon testleri tekrar geçti; M2 ürün oluşturma/düzenleme/tedarikçi/Viewer akışı tarayıcıda izole DB ile doğrulandı
- [x] README, domain, mimari, test stratejisi, ADR-0003 ve ADR-0006 güncellendi
- [x] Ayrı `uretimerp_m3_test` veritabanı kullanıldı; geliştirme veritabanı tabloları değiştirilmedi
- [x] M4 öncesinde `main` Git deposu oluşturulup doğrulanmış M3 durumu `6b47cffdefa4b10eed47b015932c4991b9543712` baseline commit olarak kaydedildi; remote yok, push yapılmadı

## M4 checklist (2026-10-23)

- [x] M3 baseline Git commit'i M4 kodundan önce oluşturuldu; sır taraması ve `.gitignore` denetimi yapıldı
- [x] Ayrı Inventory modülü, `inventory` şeması ve `20261023094506_InitialInventory` migration'ı eklendi
- [x] Opening/receipt/issue/adjustment, atomik transfer, rezervasyon oluşturma/serbest bırakma/tüketme, karşı hareket ve okuma API'leri eklendi
- [x] Append-only geçmiş trigger'ları, Catalog FK'leri, bakiye constraint'leri ve temel birim koruması eklendi
- [x] Transaction-scoped idempotency ve sıralı bakiye kilitleri, negatif/ayrılmış stok kontrolü eklendi
- [x] Admin+CSRF yazma, Viewer okuma kontrolleri gerçek PostgreSQL entegrasyon testinde doğrulandı
- [x] Backend build ve M1–M4 regresyon testleri izole `uretimerp_m4_test` veritabanında çalıştı
- [x] React Inventory ekranları gerçek API'ye bağlandı; frontend lint/build/component testleri çalıştırıldı
- [x] README, domain modeli ve ADR-0007 güncellendi
- [x] Gerçek tarayıcıda izole DB üzerinde stok girişi (+2), rezervasyon (3) ve çıkış (-4) doğrulandı; son Available 6

M4 doğrulama notu: Gerçek PostgreSQL 17.11, Docker gerektirmeyen geçici yerel sunucuda `127.0.0.1:55432` üzerinde çalıştı. Yalnızca yeni `uretimerp_m4_test` veritabanına migration ve sentetik test verileri yazıldı. 19 birim ve 7 gerçek PostgreSQL entegrasyon testi geçti, skip 0. Frontend lint/build ve 10 component testi geçti. Migration geçmişinde `20261023094506_InitialInventory` var, EF model farkı yok; ledger/bakiye mutabakat sorgusu 0 sapma buldu. İlk entegrasyon koşusunda rezervasyon olayının EF tarafından update izlenmesi hatası ve ilk frontend koşusunda miktar deseni hatası bulundu; ikisi düzeltilip tüm testler tekrar geçti. Gerçek tarayıcı ekran görüntüsü [m4-browser-verification.jpg](m4-browser-verification.jpg) dosyasında. Docker Desktop/Engine bu makinede yok; Compose testi yapılmadı.

## M5 checklist (2026-10-23)

- [x] M4 değişiklikleri sır ve Git denetiminden sonra `b1b033ce35c955b3fb36956e39cb6c821bc587c1` commit'ine alındı
- [x] Ayrı Production Orders modülü, `production` şeması ve `20261023100919_InitialProductionOrders` migration'ı eklendi
- [x] Released BOM'un doğrudan satırları değişmez snapshot olarak saklandı; versiyon değişikliği eski emri etkilemiyor
- [x] Draft/Released/InProgress/Completed/Cancelled geçişleri, kısmi çıktı ve sıfır çıktıda güvenli iptal uygulandı
- [x] Release rezervasyonu, bileşen tüketimi, mamul girişi ve emir güncellemesi aynı PostgreSQL transaction'ına alındı
- [x] İdempotency anahtarı, emir kilidi, sıralı stok kilidi ve başka emrin rezervasyonunu kullanma engeli doğrulandı
- [x] Admin+CSRF yazma, Viewer okuma, sunucu tarafı ürün/BOM arama ve sayfalama React ekranında uygulandı
- [x] Gerçek PostgreSQL 17.11 üzerinde izole `uretimerp_m5_test` veritabanında 22 birim ve 9 entegrasyon testi geçti; skip 0
- [x] Frontend lint/build ve 12 component testi geçti
- [x] Tarayıcıda sentetik `WO-BROWSER-M5-001` Draft → Released → InProgress → Completed, malzeme rezervasyonu ve 1 mamul girişi doğrulandı
- [x] README, domain modeli, mimari, test stratejisi ve ADR-0008 güncellendi
- [x] Geliştirme veritabanı değiştirilmedi; sırlar repo içine yazılmadı

M5 doğrulama notu: Production Orders migration'ı izole test veritabanının EF geçmişinde mevcut; `has-pending-model-changes` model farkı bulmadı. PostgreSQL testleri yetersiz stokta atomik rezervasyon reddini, hedef depo hatasında tüm tüketim/girişin rollback'ini, eşzamanlı çıktı çakışmasını, tekrar denemede tek kayıt kalmasını, tam üretim ledger–bakiye mutabakatını ve sıfır çıktıda rezervasyon serbest bırakmayı içerir. Tarayıcı kanıtı [m5-browser-verification.jpg](m5-browser-verification.jpg) dosyasındadır. M5'te kısmi çıktıdan sonra iptal ve erken kapatma bilinçli kapsam sınırıdır. Docker Desktop/Engine yoktur; testler yerel gerçek PostgreSQL 17.11 sunucusunda çalışmıştır.

## M6 checklist (2026-10-23)

- [x] M5 `ab4228f69b731772fc8a5f3daa99a75363d14c37` commit'i ve temiz başlangıç doğrulandı; GitHub remote yok, push yapılmadı
- [x] M6A Procurement ayrı `procurement` şeması ve `20261023103440_InitialProcurement` migration'ı ile uygulandı; M6A birim, frontend ve gerçek PostgreSQL entegrasyon testleri geçtikten sonra M6B'ye başlandı
- [x] Tedarikçi–ürün bağı, tek para birimi, fiyat/toplam, Draft/Confirmed/PartiallyReceived/Received/Cancelled, kısmi kabul ve geçmiş uygulandı
- [x] Mal kabulü ve Inventory Receipt aynı PostgreSQL transaction'ında; tekrar anahtarı, benzersiz referans, miktar aşımı, eşzamanlılık ve çok satırlı rollback test edildi
- [x] M6B Sales ayrı `sales` şeması ve `20261023164216_InitialSales` migration'ı ile uygulandı; Customer kodu/iletişim/aktiflik ve FinishedProduct siparişleri eklendi
- [x] Stoksuz Confirmed talep, kısmi tahsis, siparişe özel rezervasyon, kısmi/tam sevkiyat, iptal/rezervasyon serbest bırakma ve geçmiş uygulandı
- [x] Sales/Inventory ortak transaction, idempotency, eşzamanlı sevkiyat ve ikinci stok işleminde rollback gerçek PostgreSQL üzerinde doğrulandı
- [x] Admin+CSRF yazma ve Viewer salt okuma; satın alma, müşteri ve satış React sayfaları gerçek API ile çalışıyor
- [x] Gerçek tarayıcıda `PO-BROWSER-M6-001` [kabulü](m6-procurement-browser-verification.jpg) ve `SO-BROWSER-M6-001` [tahsis/sevkiyatı](m6-browser-verification.jpg) tamamlandı
- [x] Backend build 0 uyarı/0 hata; M1–M6 regresyonunda 26 birim ve 14 gerçek PostgreSQL entegrasyon testi geçti, skip 0
- [x] Frontend lint/build ve 17 component testi geçti; M0 belge doğrulaması ve 4 fixture testi geçti
- [x] Procurement ve Sales EF modellerinde bekleyen migration farkı yok; ledger/rezervasyon-bakiye mutabakatında 0 sapma
- [x] README, domain, mimari, test stratejisi ve ADR-0009 güncellendi; geliştirme veritabanına yazılmadı, sırlar repo dışında

M6 kapsam sınırı: Kısmi mal kabul veya kısmi sevkiyattan sonra iptal/iade, fatura, ödeme, kur/vergi dönüşümü ve otomatik MRP bu aşamada yoktur. Docker Desktop/Engine bu makinede bulunmadığından Compose yolu ayrıca doğrulanmadı; bütün PostgreSQL testleri gerçek yerel PostgreSQL 17.11 sunucusunda ayrı `uretimerp_m6_test` veritabanında yapıldı.

## M7 checklist (2026-10-23)

- [x] Planning modülü, `planning` şeması ve `20261023171301_InitialPlanning` migration'ı eklendi; EF model farkı yok
- [x] Günlük ve depo bazında netleştirme; satış tahsisi/üretim rezervasyonunu çift saymama; tarihli satın alma/üretim girişleri uygulandı
- [x] Released ve sabit alt BOM revizyonu, yarı mamul stok netleştirmesi, ortak ham madde talebi ve öneri başına talep yolları eklendi
- [x] Ürün bazında yönetilebilir takvim günü süreleri, bağlı tedarikçi seçimi, eksik veri ve geç tarih uyarıları eklendi
- [x] `REPEATABLE READ` tutarlı kaynak snapshot'ı, SHA-256 hash, aktör, sürüm ve PostgreSQL trigger ile değişmez plan geçmişi eklendi
- [x] Admin+CSRF plan/politika yazması; Viewer paged sonuç/geçmiş okuması; gerçek API kullanan React ekranı eklendi
- [x] Gerçek PostgreSQL 17.11 üzerindeki ayrı `uretimerp_m7_test` veritabanında M1–M7 regresyonu: 35 birim + 16 entegrasyon testi geçti, skip 0; Planning API testi ayrıca test başına geçici veritabanı kullanıyor
- [x] Gerçek Sales allocation ve açık Production Order malzeme rezervasyonu aynı plan koşusunda çift sayılmadan netlendi; günlük bucket ve öneri miktarları PostgreSQL entegrasyon testinde doğrulandı
- [x] Frontend lint/build ve 19 component testi geçti; migration geçmişi ve EF model farkı kontrol edildi
- [x] README, domain, mimari, test stratejisi ve ADR-0010 güncellendi; geliştirme veritabanına yazılmadı
- [x] Gerçek tarayıcıda temiz geçici PostgreSQL veritabanındaki `SO-3B5B18A717` satış talebi → MRP çalıştırma → 6 mamul üretim, 12 ham madde satın alma önerisi, iki talep yolu ve `LateRelease` uyarısı doğrulandı

M7 kapsam sınırı: Öneriler otomatik satın alma veya üretim emrine dönüşmez. Depolar arasında havuzlama/transfer, iş günü ve tatil takvimi, kapasite ve maliyet optimizasyonu yoktur. Süre veya BOM eksikse güvenli uyarı verilir. Performans için 900 ürün, 600 iki seviyeli BOM, 27.900 günlük bucket ve 900 öneri üreten sentetik motor testi tek koşuda 133 ms ölçüldü (veritabanı okuma/yazma hariç); resmî geçme eşiği belirlenmedi. Docker Compose bu makinede Docker Desktop/Engine olmadığı için ayrıca doğrulanmadı; gerçek PostgreSQL 17.11 yerel sunucuda kullanıldı.

Tarayıcıdaki ilk plan denemesi, M6 `SalesApiTests` rollback testinin bilerek bıraktığı eşleşmeyen Sales allocation/Released Inventory reservation kaydı yüzünden güvenli 409 ile durdu. Kök neden testteki `ReleaseForSalesAsync` ile oluşturulan sentetik tutarsızlıktır; MRP bu kaynağı sessizce kullanmaz. Temiz M7 test veritabanında aynı ekran akışı başarıyla tekrarlandı; geliştirme veritabanı etkilenmedi. M7 entegrasyon testi normal koşuda kendi geçici veritabanını siler.

M3 doğrulama notu: `20261023091401_InitialBom` ve `20261023092212_CatalogBomIntegrity` migration'ları izole test DB'sine uygulandı; EF model farkı yok. İlk migration koşusu FK parametre sırası nedeniyle, ilk BOM entegrasyon koşusu Draft satırlarının benzersiz pozisyon çakışması nedeniyle başarısız oldu; ikisi de düzeltildi, son tam test koşusu geçti. Tarayıcıda sentetik Admin ile ürün oluşturma/düzenleme ve iki tedarikçi bağlantısı, Viewer ile salt okunur erişim; ayrıca Archived alt sürümüne bağlı Released BOM'un 2 birim üretim için 14 kg toplam ihtiyacı görüldü. Docker bu makinede yok; testler gerçek yerel PostgreSQL 17.11 üzerinde yapıldı.

## M8 checklist (2026-10-24; yerel ve GitHub Actions kapıları geçti)

### Ön kontrol ve M8A

- [x] M7 commit ve temiz başlangıç doğrulandı; M6 rollback testinin paylaşılan test veritabanında bıraktığı sentetik rezervasyonun kök nedeni belirlendi.
- [x] Tüm PostgreSQL entegrasyon testleri test başına ayrı, otomatik silinen veritabanı kullanıyor. İki tam koşuda 16/16 geçti, çalışma sırası farklıydı; geçici veritabanı kalmadı.
- [x] Ayrı Reporting modülü, gerçek PostgreSQL özetleri, altı rapor ailesi, sunucu tarafı filtre/sıralama/sayfalama ve UTF-8 CSV eklendi.
- [x] React yönetim paneli gerçek API verilerini, grafikleri, boş/yükleniyor/hata durumlarını ve CSV dışa aktarımı gösteriyor.
- [x] Para toplamları para birimine, toplu miktarlar temel ölçü birimine göre ayrıldı; sipariş tutarları gelir/gider diye etiketlenmedi.
- [x] M8A kapısı: backend 35 birim + 17 gerçek PostgreSQL entegrasyon testi; frontend lint/build ve 21 component testi geçti, atlama yok.
- [x] ADR-0011 ile veri kaynakları, tarih anlamı ve mevcut stok anlık görünümü açıklandı. Reporting salt okunur olduğu için migration eklenmedi.

### M8B ve M8C

- [x] Güvenlik ve bağımlılık denetimi tamamlandı; ürün değişikliği/BOM release için transaction içinde append-only audit, login rate limit, HTTPS/HSTS ve güvenilir proxy ayarı eklendi. Bulgular [M8 güvenlik raporunda](M8_SECURITY_REVIEW.md).
- [x] Yapılandırılmış HTTP logları, correlation ID, HTTP/DB/MRP ölçümleri ve readiness endpoint eklendi; gerçek testte ölçüm olayları gözlendi.
- [x] Gerçek PostgreSQL performans senaryosu 900 ürün ve 600 BOM ile 3 MRP + 5 okuma tekrarı; ortalama/p95 ve EXPLAIN ANALYZE [performans raporunda](M8_PERFORMANCE.md).
- [x] Tüm 11 migration temiz izole DB'de uygulandı; sekiz EF context modelinde bekleyen değişiklik yok. Ledger/rezervasyon ve MRP değişmezliği mevcut PostgreSQL regresyon testleriyle doğrulandı.
- [x] pg_dump/pg_restore 17.11 yeni izole veritabanında doğrulandı; aynı hedefe tekrar restore reddedildi. [Operasyon belgesi](OPERATIONS.md).
- [x] M8B kapısı: backend 35 birim + 19 gerçek PostgreSQL entegrasyon testi, frontend 21 component testi; build/lint ve 4 belge fixture testi geçti, skip 0.
- [x] PR ve `main` için PostgreSQL 17 service, .NET restore/build/test, frontend `npm ci`/audit/lint/build/test ve belge kontrolleri içeren tek CI workflow yazıldı.
- [x] Yedi yerel commit'in ağaçlarında `.env`, DB, build çıktısı, `node_modules` ve private key tarandı. Şifre/token eşleşmeleri yalnız Compose ortam değişkeni referansı ve frontend parametre adlarıydı; dört eski ekran görüntüsü sentetik veri açısından görsel olarak incelendi.
- [x] İzole PostgreSQL HTTP E2E testi ham madde/ürün, tedarikçi/müşteri, Released BOM, satın alma/kabul, üretim rezervasyonu/çıktısı, satış tahsisi/sevkiyatı, yeni talep/MRP ve dashboard/altı raporu doğruladı. Her stok aşamasında ledger/bakiye ve rezervasyon eşitliği denetlendi.
- [x] Ayrı tarayıcı test DB'sine aynı HTTP senaryosu uygulanarak Overview'da 2 satış, 1 satın alma, 1 kabul, 1 sevkiyat, 2 tamamlanan ürün ve iki MRP önerisi gerçek React ekranında görüldü. [Ekran görüntüsü](m8-dashboard-browser-verification.jpg). Tarayıcı giriş/rapor kontrolü yaptı; 14 iş adımının mutasyonları HTTP test istemcisiyle yürütüldü. Test DB temizlendi.
- [x] Son yerel regresyon: backend restore/build 0 uyarı/hata, 35 birim + 20 gerçek PostgreSQL entegrasyon testi, skip 0; frontend `npm ci`/audit (0 açık)/lint/build + 21 component testi; belge doğrulaması + 4 fixture testi geçti. Açık Vite sürecinin kilitlediği `esbuild.exe` nedeniyle ilk `npm ci` başarısız oldu; Vite kapatılıp temiz kurulum ve tüm frontend testleri başarıyla tekrarlandı.
- [x] M8A (`38266a7`), M8B (`852e498`) ve M8C değişiklikleri anlamlı commit'lere ayrıldı; çalışma ağacı temiz.
- [x] `origin` verilen GitHub repository'sine bağlandı; [ilk `main` Actions koşusunda](https://github.com/rmznacr/UretimERP/actions/runs/40025304977) backend 35 birim + 20 gerçek PostgreSQL entegrasyon testi (skip 0), frontend 21 component testi ve 4 belge fixture testi geçti. Restore/build/lint/audit işleri de geçti.
- [x] Uygulama hosting'i, GitHub release ve `v1.0.0` etiketi bu görevin kapsamı dışında tutuldu; oluşturulmadı.

## GitHub proje yönetimi önerisi
- Issues: her vertical slice için iş kartı; acceptance criteria açık.
- Labels: `area:backend`, `area:frontend`, `area:domain`, `area:infra`, `type:bug`, `type:feature`, `priority:high`.
- Milestones: M1..M8 GitHub arayüzünden açılabilir.
- Branch: `main` stabil, `feat/m1-identity`, `fix/m4-stock-locking` gibi feature branch'ler.
- PR: küçük/kapsamı belli; tests+screenshots (varsa)+migrations ve ADR bağlantısı.
