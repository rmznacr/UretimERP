# ADR-0001: Modular monolith ile başla

- **Durum:** Accepted
- **Tarih:** 2026-10-22

## Bağlam
Proje tek geliştirici + Codex iş akışıyla, 8 GB RAM düzeyinde yerel geliştirme hedefliyor. Amaç servis sayısını değil, ERP kurallarını ve yönetimi öğrenmek.

## Karar
Bir deploy, bağımsız domain modülleri, tek PostgreSQL; modüller mümkün oldukça sözleşmeler üzerinden haberleşir. İlk aşamada mesaj broker ve mikroservis yok.

## Sonuçlar
Geliştirme ve debug kolaylaşır; modül sınırlarını korumak için architecture tests/review zorunludur. İleride ölçülen ihtiyaç oluşursa bileşen ayrıştırılabilir.
