# Demo fabrika — Masaya dayalı doğrulanabilir senaryo

Sentetik ürün: `DESK-01` ahşap masa. İlk BOM revizyonu `BOM-DESK-01-R1`.

**1 masanın üretimi için:** 1 tabla (`TOP-01`), 4 ayak (`LEG-01`), 16 vida (`SCREW-01`).

**Sipariş:** 10 masa. Sistem 10 tabla, 40 ayak ve 160 vida gerektirdiğini bulmalı.

**Başlangıç ham madde stoku:** 10 tabla, 30 ayak, 200 vida. Bu nedenle **10 ayak eksiktir**; diğer iki malzeme yeterlidir.

**İş akışı:**
1. Satış siparişi `SO-001` oluşturulur.
2. BOM ile malzeme açığı hesaplanır; satın alma talebi `PR-001` 10 ayak için açılır.
3. Depoya 10 ayak mal kabulü yapılır. Ayak stoku 40 olur.
4. Üretim emri `WO-001`, 10 masa ve BOM-R1 ile açılır; gerekli stok ayrılır.
5. Üretime başlanır, 10 tabla + 40 ayak + 160 vida sarf edilir.
6. 10 masa tamamlanarak mamul deposuna kaydedilir.
7. Beklenen ham madde kalanları: tabla 0, ayak 0, vida 40; mamul masa 10.

Bu sayılar `samples/woodworking_demo.json` ile doğrulanır. Demo verisi gerçek ticari bilgi içermez.

**Negatif senaryo:** Mal kabulünden önce 10 masa için malzeme ayırma işlemi onaylanmamalı (ayak eksiği vardır).

**Sürüm senaryosu:** Daha sonra 1 masaya 18 vida gerektiği bir BOM-R2 yayımlansa dahi WO-001 onaylı BOM-R1 miktarlarıyla kalır.
