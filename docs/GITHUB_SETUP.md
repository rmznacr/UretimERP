# GitHub'a yükleme — Windows PowerShell

Bu arşiv uygulama değil, **M0 proje başlangıç deposudur**. Tamamlanan dosyaları GitHub'a yükleyip sonra M1 kodlamasını Codex ile yapacağız.

## Arşivi aç
İndirdiğin `UretimERP_GitHub_Starter.zip` dosyasını dosya gezgininden `C:\Projects` gibi bir yere çıkart. Sonuçta `C:\Projects\UretimERP\README.md` bulunmalı.

PowerShell:
```powershell
cd C:\Projects\UretimERP
python scripts/validate_docs.py
python -m unittest discover -s tests/spec -p 'test_*.py'
```

## Git ile ilk commit
```powershell
git init -b main
git add .
git commit -m "docs: initialize manufacturing ERP architecture and roadmap"
```

## GitHub CLI (gh) varsa
Kendi GitHub hesabınla kimlik doğrulaması yap (`gh auth login`) ve ardından:
```powershell
gh repo create uretim-erp --public --source . --remote origin --push
```

## gh yoksa
GitHub'da `uretim-erp` adlı **boş** public repository oluştur. İlk oluşturma sırasında ayrıca README/.gitignore/LICENSE üretme (bu dosyalar zaten var). GitHub'ın verdiği URL ile:
```powershell
git remote add origin https://github.com/YOUR_USERNAME/uretim-erp.git
git push -u origin main
```

## Yayınlamadan önce
- `.env`, şifre, token, gerçek müşteri bilgisi veya özel bağlantı bilgisi ekleme.
- `LICENSE` MIT olarak hazırlandı; lisans politikasını değiştirmek istersen yayın öncesi değerlendir.
- GitHub About: `Open-source manufacturing ERP learning project: BOM, work orders, inventory ledger, MRP, and modular architecture.`
- Topics: `erp`, `manufacturing`, `aspnetcore`, `react`, `postgresql`, `ddd`, `modular-monolith`, `portfolio`.
- GitHub Issues / Projects / Milestones etkinleştir.
- CI'nin `Repository planning checks` olarak çalışmasını bekle; henüz uygulama build pipeline'ı değildir.

Sonraki adım: [Codex Milestone M1 prompt](CODEX_M1_PROMPT.md).
