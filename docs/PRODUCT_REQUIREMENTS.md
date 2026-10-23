# Ürün Gereksinimleri — UretimERP (Taslak v0.1)

## Amaç
Bir mobilya üretim fabrikasının müşteri siparişinden ürün sevkiyatına kadar temel operasyonlarını tek sistemde izlemek. Bu proje öncelikle teknik öğrenim ve GitHub portföyü içindir; ticari veya mevzuata uygun canlı ERP iddiası taşımaz.

## Hedef senaryo
Örnek firma, masa üretir. Bir sipariş, sipariş edilen ürün ve miktarına göre reçete (BOM) üzerinden malzeme ihtiyacı oluşturur. Eksik malzemeler satın alma talebine dönüşür. Uygun malzeme bulunduğunda üretim emri açılır, sarf edilen malzemeler stok hareketi olarak kaydedilir ve tamamlanan ürün bitmiş ürün deposuna alınır.

## İlk sürüm (v1) sınırları
- Tek tüzel kişi; tek fabrika; ham madde ve mamul deposu
- TL para birimi; gerçek ödeme, vergi, e-fatura ve bordro yok
- Malzemeler, ürünler, birimler, depolar, müşteriler ve tedarikçiler
- Versiyonlu BOM; M3'te açık alt reçete sürümüne bağlanan çok seviyeli hesaplama
- Üretim emri; stok giriş/çıkış/transfer/sarf; kısmi mal kabul
- İzlenebilir iş kaydı ve basit raporlar
- Admin, Sales, Procurement, Warehouse, Production, Viewer rolleri (yetkiler API'de kontrol edilir)

## Kapsam dışında (v1)
Resmî muhasebe, insan kaynakları, çok şirketli işletim, barkod donanımı, gerçek kargo ve banka entegrasyonları, ücretli SaaS, mobil uygulama, gerçek müşteri verisi.

## Temel kullanıcı hikâyeleri
- **Satış:** Bir müşteri için sipariş oluşturur ve durumunu izler.
- **Depo:** Malzeme kabulü yapar; mevcut/ayrılmış/kullanılabilir stok farkını görür.
- **Satın alma:** Malzeme açığını görüp satın alma talebi üretir.
- **Üretim planlama:** Aktif BOM sürümünü seçerek üretim emri oluşturur.
- **Üretim çalışanı:** Serbest bırakılmış emre karşı sarf işlemi ve tamamlanan ürün kaydı yapar.
- **Yönetici:** Kim hangi kritik işlemi ne zaman yaptı, görebilir.

## Başarı ölçütleri
1. Örnek senaryo, baştan sona gerçek veritabanı üzerinden tekrarlanabilir.
2. Aynı malzeme için eşzamanlı rezervasyonlar negatif stok oluşturamaz.
3. Gönderilmiş/işlenmiş stok hareketi silinmez; ters hareketle düzeltilir.
4. Aktif üretim emrinin kullandığı BOM revizyonu sonradan değiştirilemez.
5. Yetkisiz kullanıcı başka rolün kritik mutasyonlarını yapamaz.
6. Sistem çökmesi ve aynı isteğin tekrar gelmesi durumları testlerle kapsanır.
7. GitHub Actions en azından temel build/test süreçlerini M1'den itibaren çalıştırır.

## Kritik ürün soruları (milestonelarda karara bağlanacak)
- Fire, hurda ve kısmi üretim v1'de hangi akışa bağlanacak?
- İade ve iptaller için hangi stok ters kayıtları kullanılacak?
- Üretim maliyeti standart mı fiili mi hesaplanacak? (sonraki aşama)
- Birim dönüşümü ve çok seviyeli BOM kapsamı ne zaman başlayacak?
