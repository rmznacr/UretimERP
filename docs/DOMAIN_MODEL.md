# Domain model — kurallar ve değişmezler

## Ana varlıklar
- **Item**: benzersiz SKU, ad, açıklama, tür (RawMaterial, SemiFinished, FinishedProduct, Consumable), temel ölçü birimi, aktiflik.
- **Unit**: benzersiz kod, ad, sembol, aktiflik; M2'de tek temel birim, dönüşüm katsayısı yok.
- **Warehouse**: benzersiz kod, ad, açıklama, aktiflik; stok bağlantısı M4'te kurulacak.
- **Supplier**: benzersiz kod, firma adı, iletişim alanları ve aktiflik.
- **ItemSupplier**: ürün ve tedarikçi arasında çoktan çoğa bağ; aynı çift yalnızca bir kez kaydedilir.
- **Bom**: Üretilen aktif FinishedProduct/SemiFinished ürün, reçete kodu, versiyon, baz miktar/birim, Draft/Released/Archived durum, varsayılanlık, revision token ve UTC zamanları.
- **BomLine**: Bileşen ürün, pozisyon, baz miktar başına pozitif tüketim ve bileşenin temel birimi; yarı mamul için belirli Released alt BOM ID'si isteğe bağlıdır.
- **SalesOrder**: Sipariş sahibi, sipariş satırları ve durum.
- **WorkOrder**: Ürün, üretim hedefi, seçilen BOM revizyonu, durum ve rezervasyon bağlantısı.
- **StockEntry**: Stok tipi, ürün, depo, miktar (+/-), kaynak belge, tarih, komut anahtarı. Eklemeli hareket defteri.
- **StockReservation**: Kaynak belge, ürün, depo, miktar, durum; rezervasyon hareketi physical stock'u değiştirmez.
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

## Durum akışları (başlangıç tasarımı)
```mermaid
stateDiagram-v2
    [*] --> Draft
    Draft --> Released: Release
    Draft --> Cancelled: Cancel
    Released --> InProgress: Start
    Released --> Cancelled: Cancel (no consumption)
    InProgress --> Completed: Finish
    InProgress --> Cancelled: Reverse & cancel
    Completed --> [*]
    Cancelled --> [*]
```

## İyileştirmeye açık kararlar
- Kısmi üretim ve fire kayıtlarının modeli M5'te testlerle tasarlanacak.
- Stok bakiyesi ledger üzerinden hesaplanabilir veya atomik güncellenen projection tablosunda tutulabilir. İkincisi varsa ledger ana doğruluk kaynağı olmaya devam eder.
- V1 tek bir baz stok birimini kullanır; tam birim dönüşümü için ayrıca ADR gerekir.
