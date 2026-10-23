# Codex görev tanımı — M1: Çalışan omurga

Bu metni Codex'e, `UretimERP` repository kökünden ver.

---

Sen kıdemli bir .NET/React mühendisisin. Bu GitHub deposundaki AGENTS.md, README.md, docs/PRODUCT_REQUIREMENTS.md, docs/ARCHITECTURE.md, docs/DOMAIN_MODEL.md, docs/ROADMAP.md ve docs/decisions/*.md dosyalarını incele. Görevin **yalnızca M1**: derlenebilir, yerelde çalıştırılabilir, entegre, testli backend/frontend omurgası oluşturmak. ERP modüllerinin ileri aşamalarına başlamayacaksın.

## Hedef
- ASP.NET Core 10 backend, React + TypeScript (Vite) frontend, PostgreSQL/EF Core, tek Docker Compose ile yalnızca database.
- `backend/UretimERP.slnx` ve `frontend/` oluştur.
- API'de `/health` gibi gerçek health endpoint, OpenAPI sözleşmesi ve sunucu doğrulamalı yetkilendirme.
- Gerçek PostgreSQL'e bağlı kullanıcı oturumu kur: ASP.NET Core Identity kullan; local geliştirmede CSRF/CORS/cookie mimarisini açık biçimde belgele. Farklı origin ile cookie gerekiyorsa güvenli bir proxy/same-origin yaklaşımını tercih et. Rol bazlı örnek korumalı endpoint ve test ekle.
- Kullanıcı kurulumu development ortamıyla sınırlı, tekrarlanabilir ve ilk açılışta güvenli olsun. Repo içine sabit admin şifresi koyma; parolalar çevresel değişken veya kurulum mekanizmasıyla sağlansın.
- React'te iyi tasarlanmış temel shell: giriş ekranı, oturum durumu, sidebar ve boş modül sayfaları **yalnızca henüz geliştirilmedi etiketiyle**. Gerçek olmayan KPI/iş verisi üretme.
- PostgreSQL migration, örnek `.env.example`, hata standardı, logging, temel validation.
- xUnit unit testleri ve mümkünse Docker/Testcontainers ile entegre PostgreSQL testleri. Docker yoksa testleri açıkça skip et ve nedenini raporla; geçmemiş testleri geçmiş gibi yazma.
- Frontend lint, build ve uygun temel component testleri ekle.
- CI iş akışını M1 kaynak koduna uygun backend test/build ve frontend lint/build/test ile genişlet. M0 doküman iş akışını koru.
- README'yi gerçek çalışma komutları ile güncelle. Kurulum Windows PowerShell üzerinde de uygulanabilir olmalı.

## Mimari sınırlar
- Modüler monolith. M1'de Identity ve yalnızca Catalog modülünün boş interface/host düzeni yeterli.
- Karmaşıklık ekleme: RabbitMQ, Redis, Kubernetes, AI, multi-tenancy, gerçek muhasebe veya mikroservis yok.
- Rastgele mock data, hardcoded kullanıcı, sahte API sonucu yok.
- Testler ile gerçek uygulama davranışı arasında ayrım yap.

## Tamamlama kanıtı
1. `dotnet restore`, `dotnet build`, `dotnet test` çıktıları.
2. `npm ci`, `npm run lint`, `npm run build`, `npm run test` çıktıları.
3. Migration + database başlatma ve giriş/rol endpointleri için istek sonuçları.
4. Uygulamanın çalıştırılma komutları, klasör ağacı, eklenen dosyalar, bilinen eksikler.
5. Testler başarısızsa kök neden ve yapılan düzeltmeler; M1'den sonra yeni modüle geçme.

Kod, test, düzeltme ve dokümantasyonu aynı görevde bitir. Ancak mevcut dosyaların silinmesi, tehlikeli migration veya gizli bilgi ifşası gerekiyorsa işlemi yapma ve riski raporla.

---
