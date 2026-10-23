# ADR-0002: Stok için eklemeli hareket defteri

- **Durum:** Accepted (tasarım ilkesi, uygulama M4)
- **Tarih:** 2026-10-22

## Karar
Stok giriş, çıkış, transfer ve sarfın kaynağı immutable `StockEntry` kayıtlarıdır. İşlenmiş hareket silinmez; ters hareket ile telafi edilir. Rezervasyon fiziksel stoğu düşürmez, kullanılabilir stoğu etkiler. Eşzamanlılık kontrolü uygulama/UI dışında database transaction ile sağlanır.

## Neden
ERP'de hareket geçmişi ve tutarlılık, CRUD kolaylığından daha önemlidir.

## Sonuç
Kayıt sayısı artabilir; performant sorgular için projection/tablo gerekebilir. Projection ledger ile doğrulanabilir olmalı. M4'te concurrency stratejisi ADR ile detaylandırılır.
