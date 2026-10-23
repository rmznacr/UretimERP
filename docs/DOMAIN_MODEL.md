# Domain model — kurallar ve değişmezler

## Ana varlıklar
- **Item**: benzersiz SKU, ad, açıklama, tür (RawMaterial, SemiFinished, FinishedProduct, Consumable), temel ölçü birimi, aktiflik.
- **Unit**: benzersiz kod, ad, sembol, aktiflik; M2'de tek temel birim, dönüşüm katsayısı yok.
- **Warehouse**: benzersiz kod, ad, açıklama, aktiflik; Inventory bakiyesi ve hareketleri depoya bağlanır.
- **Supplier**: benzersiz kod, firma adı, iletişim alanları ve aktiflik.
- **ItemSupplier**: ürün ve tedarikçi arasında çoktan çoğa bağ; aynı çift yalnızca bir kez kaydedilir.
- **Bom**: Üretilen aktif FinishedProduct/SemiFinished ürün, reçete kodu, versiyon, baz miktar/birim, Draft/Released/Archived durum, varsayılanlık, revision token ve UTC zamanları.
- **BomLine**: Bileşen ürün, pozisyon, baz miktar başına pozitif tüketim ve bileşenin temel birimi; yarı mamul için belirli Released alt BOM ID'si isteğe bağlıdır.
- **Customer**: benzersiz kod, firma/iletişim bilgileri ve aktiflik; ilişkili siparişler için hard delete yok.
- **PurchaseOrder / PurchaseLine / PurchaseEvent**: tedarikçi, hedef depo, tek para birimi, `decimal` fiyat, değişmez kalem snapshot'ı ve eklemeli kabul geçmişi; kabul miktarı ve kalan miktar satırda izlenir.
- **SalesOrder / SalesLine / SalesAllocation / SalesEvent**: müşteri ve kaynak depo snapshot'ı, FinishedProduct talebi, siparişe ait Inventory rezervasyon bağlantısı, sevk edilen/kalan miktar ve eklemeli olay geçmişi.
- **ProductionOrder**: benzersiz iş emri numarası, üretilen ürün, sabit BOM ID/versiyon/baz miktar, hedef/üretilen/kalan miktar, kaynak/hedef depo, planlanan ve gerçekleşen UTC zamanlar, durum, açıklama ve oluşturan kullanıcı.
- **ProductionMaterial / ProductionReservation / ProductionEvent**: doğrudan BOM satırlarının değişmez miktar/birim snapshot'ı, emre ait Inventory rezervasyon bağı ve eklemeli durum/çıktı/idempotency geçmişi.
- **InventoryOperation**: benzersiz idempotency anahtarı, istek özeti, aktör, UTC zaman ve işlem sonucu; transferin iki ayağını ve karşı hareketi gruplar.
- **StockEntry**: ürün, depo, temel birim, imzalı miktar, aktör/zaman/gerekçe/kaynak referansı; eklemeli fiziksel stok hareket defteri.
- **StockBalance**: ürün+depo başına transaction içinde güncellenen OnHand/Reserved projeksiyonu; Available hesaplanır.
- **StockReservation**: kaynak referansı, ürün/depo/birim, ilk ve kalan miktar, Active/Released/Consumed durum; fiziksel stok yaratmaz veya azaltmaz.
- **ReservationEvent**: rezervasyon yaratma, serbest bırakma, tüketim ve geri alma için eklemeli olay kaydı.
- **PurchaseRequest**: Malzeme, talep miktarı, durum ve bağlantılı eksiklik.
- **AuditEntry**: Aktör, zaman, eylem, varlık referansı, önce/sonra özeti (hassas veri hariç).

## Temel kurallar
1. `OnHand = Σ(posted StockEntry.quantity)` ürün+depo bazında.
2. `Available = OnHand - ActiveReserved`; ayrılmış miktar negatif olamaz, available < 0 olamaz.
3. Miktar hesapları `decimal`; para ve birimler `float/double` ile temsil edilmez.
4. İşleme alınan stok kayıtları **güncellenmez/silinmez**; geri alma ters kayıt gerektirir.
5. Aynı iş hareketinin tekrar gönderilmesi yeni kayıt oluşturmamalıdır (benzersiz idempotency key).
6. Released BOM salt okunurdur; yeni BOM revizyonu açılır. İş emri belirli revizyona bağlanır.
7. Üretim başlangıcında uygun BOM ve gerekli malzemelerin kontrolü yapılır.
8. Durum geçişleri sunucu tarafından doğrulanır; örn. `Completed → InProgress` geçişi yasaktır.
9. Çok seviyeli BOM eklendiğinde döngü (`A → B → A`) engellenir.
10. Her stok etkileyen işlem yetki kontrolü ve açıklanabilir kaynak doküman gerektirir.
11. M2 SKU ve ana kayıt kodları normalize edilmiş büyük harf biçiminde benzersizdir; veritabanı unique index ve check constraint ile korur.
12. Ürün temel birimi mevcut ve yeni atama için aktif olmalıdır. Ürün–tedarikçi referansları gerçek kayıtları göstermelidir.
13. M2 ana kayıtları hard delete edilmez; `IsActive` ile pasifleştirilir. Ürün/depo stok miktarı M2'de tutulmaz.
14. M3 ürün/versiyon ve kod/versiyon çiftleri benzersizdir; ürün başına en çok bir varsayılan Released BOM vardır. Release işlemi ürün bazında transaction lock ve partial unique index ile korunur.
15. Draft revision token olmadan değişmez. Released/Archived BOM içeriği API ve PostgreSQL trigger ile değiştirilemez; yeni değişiklik yeni Draft versiyondur.
16. Alt reçete açık BOM ID'sine bağlanır. Ürün yolu döngüleri reddedilir. Alt BOM arşivlense de Released üst BOM aynı alt versiyonu hesaplar.
17. M3 dönüşüm katsayısı içermez; BOM ve bileşen miktar birimleri ürünlerin temel birimleriyle aynı olmalıdır. Yaprak ihtiyaçlar `decimal` ile ürün+birim bazında toplanır.
18. BOM'un kullandığı katalog ürününün temel birimi, BOM ürününün türü değiştirilemez; ilişkili kayıtlar hard delete edilmez.
19. M4 `OnHand` aynı ürün+deponun `StockEntry.QuantityDelta` toplamına, `Reserved` aktif rezervasyonların `Remaining` toplamına eşittir. Bu üç kayıt türü tek transaction içinde değişir.
20. Her fiziksel hareket eklemelidir; `Entries`, `ReservationEvents` ve `Operations` kayıtlarında PostgreSQL update/delete tetikleyicisi engeli vardır. Karşı hareket orijinal girişe ve operasyona referans verir.
21. İki eşzamanlı istekte idempotency ve sıralı ürün+depo advisory lock altında bakiye okunur; `OnHand >= Reserved >= 0` transaction ve DB constraint ile korunur.
22. Rezervasyon yaratma/serbest bırakma yalnız Reserved değerini, tüketim OnHand ve Reserved değerlerini eşit miktarda düşürür. Tüketim karşı hareketi rezervasyonu geri açar.
23. M5 emri yalnız uygun Released BOM ile açılır. Doğrudan satır snapshot'ı, BOM'un sonraki revizyonlarından etkilenmez; yarı mamul bağımsız stok kalemidir.
24. Release tüm bileşenleri tek PostgreSQL transaction'ında rezerve eder. Çıktı kaydı kendi rezervasyonlarını tüketir, mamulü hedef depoya alır ve emri aynı transaction'da günceller. Başarısızlık tüm etkileri geri alır.
25. Kısmi sonuçların bileşen tüketimi, altı ondalıkta yuvarlanmış kümülatif ihtiyaç farkıdır. Toplam üretim planı aşamaz; tekrar gönderilen idempotent işlem ikinci kez stok değiştirmez.
26. Üretim başlamadan veya sıfır çıktı varken iptal kalan rezervasyonu serbest bırakır. Kısmi çıktı sonrası iptal ve erken kapanış M5 kapsamında yasaktır.
27. M6 satın alma siparişi `Draft → Confirmed → PartiallyReceived → Received` akar; hiç kabul yoksa Draft/Confirmed iptal edilebilir. Kısmi kabul sonrası iptal/iade reddedilir.
28. Satın alma kabulü sipariş satırındaki kalan miktarı aşamaz. Kabulün her satırı Inventory Receipt oluşturur; tüm satırlar, olay kaydı ve stok bakiyeleri tek PostgreSQL transaction'ında commit edilir.
29. M6 satış siparişi yalnız aktif FinishedProduct ve temel birim kullanır. `Draft → Confirmed → PartiallyShipped → Shipped` akar; stok olmadan Confirmed olabilir. Açık talep satır miktarı eksi tahsis edilen toplam miktardır.
30. Satış tahsisi kendi `SO:` kaynak referanslı Inventory rezervasyonuna bağlıdır. Sevkiyat yalnız siparişin kendi tahsislerini tüketir; genel Inventory API'si bu rezervasyonları tüketemez/serbest bırakamaz.
31. Sevkiyat ve sipariş güncellemesi tek transaction'ında yürür. Tekrar istekte aynı anahtar/aynı payload önceki sonucu döndürür; aynı anahtar/farklı payload veya tekrar sevk referansı 409'dur. Eşzamanlı istekler sipariş ve stok kilitleriyle sınırlanır.
32. Hiç sevkiyat yapılmamış satış siparişi iptal edilince kendi tahsisleri serbest kalır. Kısmi sevkiyattan sonra iptal, iade ve erken kapatma M6 dışında tutulur.
33. M7 `ItemPlanningPolicy` ürün bazında opsiyonel satın alma/üretim süresi (0–365 takvim günü) ve bağlı tercihli tedarikçi tutar. Süre yoksa kesin tarihli öneri üretilmez; uyarı kaydedilir.
34. `PlanningRun` tek transaction içindeki `REPEATABLE READ` kaynak görüntüsünü, hash'i, algoritma sürümünü, aktörü, ufku ve hesaplanan satırları saklar. Tamamlanan run/bucket/recommendation/warning satırları PostgreSQL trigger ile değişmezdir.
35. `PlanningBucket` ürün+depo+gün bazında brüt ihtiyaç, rezervasyonla karşılanan kısım, kullanılabilir stok, tarihli giriş, net açık, planlı giriş/başlangıç ve projeksiyon tutar. Depolar birleştirilmez; otomatik transfer yoktur.
36. Sales açık miktar = sipariş miktarı − sevk; tahsis edilen ve canlı Inventory rezervasyonuyla eşleşen miktar ayrıca karşılanır. Production iş emrinin malzeme rezervasyonu açılış serbest stoğunda zaten düşülmüştür ve gelecekteki tüketim talebinde ikinci kez düşülmez. Eşleşmeyen kaynak verisi 409 ile reddedilir.
37. Eksik yarı mamul miktarı sabit BOM revizyonuna göre alt seviyeye açılır; eldeki/planlı yarı mamul öncelikle netlenir. Satın alma ve üretim önerileri yalnız plan sonucudur, gerçek sipariş veya stok işlemi değildir. Her öneri kaynak talep yolları ve miktar katkılarını saklar.
38. M8 Reporting yalnız mevcut modül tablolarını okur; yeni iş kaydı veya stok hareketi üretmez. Sipariş tutarları para birimine, toplu miktarlar birime göre gruplanır. Son MRP önerileri yalnız son kaydedilen planın sonucudur; depo bakiyesi anlık durumdur ve tarihsel bakiye olarak yorumlanmaz.
39. Ürün oluşturma/güncelleme ve BOM yayınlama olayları kaynak kayıtla aynı transaction içinde audit satırı oluşturur. Audit satırları UUID işlem kimliği, UTC zaman, aktör ve kaynak referansı taşır; PostgreSQL update/delete tetikleyicisi geçmişi eklemeli tutar.
40. M8 uçtan uca sentetik akışında satın alma kabulü ham madde `OnHand` miktarını artırır; üretim release aynı miktarı rezerve eder; sonuç kaydı sarfı ve mamul girişini atomik tamamlar; satış tahsisi mamulü rezerve eder ve sevkiyat onu tüketir. Her adımda `OnHand = SUM(StockEntry.QuantityDelta)` ve `OnHand >= Reserved >= 0` korunur. Sevk edilmiş talep yeni MRP planında açık talep sayılmaz; yeni Confirmed satış talebi satın alma ve üretim önerilerine kaynak olur.

## Durum akışları (başlangıç tasarımı)
```mermaid
stateDiagram-v2
    [*] --> Draft
    Draft --> Released: Release
    Draft --> Cancelled: Cancel
    Released --> InProgress: Start
    Released --> Cancelled: Cancel (no consumption)
    InProgress --> Completed: Finish
    InProgress --> InProgress: Partial output
    InProgress --> Cancelled: Cancel only when output = 0
    Completed --> [*]
    Cancelled --> [*]
```

## İyileştirmeye açık kararlar
- M5 kısmi üretim kaydını destekler; fire, alternatif malzeme ve kısmi çıktıdan sonra iptal/erken kapatma sonraki karar gerektirir.
- M4'te atomik güncellenen `Balances` projeksiyonu kullanılır; ledger ana doğruluk kaynağıdır. Mutabakat sorgusu ADR-0007'dedir.
- V1 tek bir baz stok birimini kullanır; tam birim dönüşümü için ayrıca ADR gerekir.
