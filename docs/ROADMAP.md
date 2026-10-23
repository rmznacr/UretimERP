# Yol haritası ve teslim koşulları

Bu liste takvim taahhüdü değildir. Milestone yalnızca çalışan, test edilmiş bir dikey iş akışı ile kapatılır.

| ID | Durum | Teslimat | Geçme kriteri |
| --- | --- | --- | --- |
| M0 | Done (docs only) | GitHub hazırlığı, ürün kapsamı, ADR, demo fixture, kalite kontrol | Belgeler ve planlama testleri geçer |
| M1 | Done (real PostgreSQL verification passed) | Çalışan API+React+PostgreSQL iskeleti, login, basit roller, CI | Local dev, gerçek login, build/test green, belgeli kurulum |
| M2 | Done (real PostgreSQL verification passed) | Ürün, birim, depo ve tedarikçi kayıtları | Yetkili oluşturma/listeleme/görüntüleme/güncelleme, veritabanı migration, doğrulama testleri |
| M3 | Done (real PostgreSQL verification passed) | BOM tasarımcısı, sürüm yaşam döngüsü ve çok seviyeli hesaplama | Released revizyon değişmez, döngü ve eşzamanlı release testleri geçer |
| M4 | Planned | Stok hareketleri, depo transferi, rezervasyon | Eşzamanlı isteklerde negatife düşmeyen stok; tekrar deneme güvenliği |
| M5 | Planned | Üretim emri, malzeme sarfı, mamul teslim | Tam transaction, durum geçişi, iptal/ters kayıt testleri |
| M6 | Planned | Satış ve satın alma süreçleri | Sipariş→eksik malzeme→satın alma→mal kabulü akışı |
| M7 | Planned | MRP planlama | Sipariş ihtiyacından stok açığı ve satın alma/üretim önerileri |
| M8 | Planned | Raporlar, audit, izleme, güvenlik ve demo release | Senaryo E2E, yük testi, risk raporu, GitHub release |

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
- [ ] Bu klasörde `.git` bulunmadığından M2 commit'i oluşturulamadı; uzak depo bağlantısı da doğrulanamadı ve push yapılmadı

M3 doğrulama notu: `20261023091401_InitialBom` ve `20261023092212_CatalogBomIntegrity` migration'ları izole test DB'sine uygulandı; EF model farkı yok. İlk migration koşusu FK parametre sırası nedeniyle, ilk BOM entegrasyon koşusu Draft satırlarının benzersiz pozisyon çakışması nedeniyle başarısız oldu; ikisi de düzeltildi, son tam test koşusu geçti. Tarayıcıda sentetik Admin ile ürün oluşturma/düzenleme ve iki tedarikçi bağlantısı, Viewer ile salt okunur erişim; ayrıca Archived alt sürümüne bağlı Released BOM'un 2 birim üretim için 14 kg toplam ihtiyacı görüldü. Docker bu makinede yok; testler gerçek yerel PostgreSQL 17.11 üzerinde yapıldı.

## GitHub proje yönetimi önerisi
- Issues: her vertical slice için iş kartı; acceptance criteria açık.
- Labels: `area:backend`, `area:frontend`, `area:domain`, `area:infra`, `type:bug`, `type:feature`, `priority:high`.
- Milestones: M1..M8 GitHub arayüzünden açılabilir.
- Branch: `main` stabil, `feat/m1-identity`, `fix/m4-stock-locking` gibi feature branch'ler.
- PR: küçük/kapsamı belli; tests+screenshots (varsa)+migrations ve ADR bağlantısı.
