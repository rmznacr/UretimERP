# ADR-0003: Serbest bırakılmış BOM revizyonları değişmez

- **Durum:** Accepted (uygulama M3)
- **Tarih:** 2026-10-22

## Karar
BOM `Draft → Released → Archived` yaşam döngüsünü izler. Released ve Archived revizyonların satırları editlenmez. Üretim emri belirli revizyona/snapshot'a bağlanır. Yeni reçete değişikliği yeni Draft versiyon gerektirir.

## Neden
Geçmiş üretim emrinin malzeme ihtiyacı, daha sonra yapılan reçete değişikliği nedeniyle sessizce değişmemeli.

## Sonuç
Sürümleme ve ekran tasarımı daha karmaşıktır, ancak izlenebilirlik ve test edilebilirlik artar.
