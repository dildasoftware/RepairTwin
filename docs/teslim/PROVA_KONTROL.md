# Canlı demo prova kontrol listesi

Bu liste, teslimden önce Windows bilgisayarında yapılacak provayı adım adım doğrulamak içindir. Her satırda **ne yapılacağı**, **ekranda ne görülmesi gerektiği** ve **kaydedilecek ekran görüntüsünün adı** yer alır. Bütün veriler sentetiktir. Gerçek müşteri adı, telefon veya seri numarası kullanma.

Ekran görüntülerini depo dışında `RepairTwin-prova\` gibi bir klasörde topla. Rapora girecek olanları sonra seçip `docs/teslim/ekran/` altına ekle. Bir adım beklenenden farklı davranırsa satırı **işaretleme**. Ne görüldüğünü not al ve STATUS.md'ye hata olarak yaz.

## 0. Hazırlık

- [ ] `git status --short --branch` temiz ve `main` ile aynı commit.
- [ ] `dotnet build RepairTwin.slnx -c Release` → 0 hata. DevExpress lisans dosyası varsa DX1000/DX1001 uyarısı görünmez.
- [ ] `dotnet test RepairTwin.slnx -c Release --no-build` → kalan test yok.
- [ ] `ollama list` içinde `gemma3:4b` var.
- [ ] Yeni, boş bir SQLite dosyası ayarlandı (`docs/teslim/CANLI_DEMO.md` içindeki `REPAIRTWIN_DB_PATH` komutu).
- [ ] Ekran kaydı programı (Windows `Win + Alt + R` veya Ekran Alıntısı Aracı → Kaydet) denendi.

## 1. Akademik masaüstü (SQLite) · föy puanının çoğu

| # | Yapılacak | Beklenen | Görüntü |
| --- | --- | --- | --- |
| 1.1 | Uygulamayı aç. DevExpress deneme penceresi çıkarsa kapat. | Ana pencere açılır, boş liste görünür. | `01-acilis.png` |
| 1.2 | **Müşteri ekle** → `Demo Müşteri`. **Cihaz ekle** → `Deneme Dizüstü`, seri no boş. | Cihaz listede görünür. | `02-musteri-cihaz.png` |
| 1.3 | Cihazın seri numarasını `DEMO-001` yap. İkinci bir deneme cihazı ekleyip sil. | Düzenleme kalıcı. Silinen cihaz listeden kalkar. | `03-cihaz-crud.png` |
| 1.4 | Cihaz için kabul aç: **Kabul bilgileri** → *Görünür hasar var*, not boş → **Bilgileri kullan**. | Not zorunlu uyarısı. | `04-kabul-dogrulama.png` |
| 1.5 | Not `Sol menteşede çatlak`, aksesuar `Şarj cihazı`. Arıza `Cihaz açılıyor, ekran görüntü vermiyor.` ile kaydet. | `RT-000001` oluşur ve **Alındı** durumunda görünür. | `05-kabul-kaydi.png` |
| 1.6 | **Kabul fişi PDF** kaydet ve aç. | Takip no, hasar notu ve aksesuar PDF'te görünür. | `06-kabul-fisi.png` |
| 1.7 | **İş emri**: teknisyen, öncelik, kategori **Görüntü**, teşhis `Ekran bağlantısı kontrol edilecek.` | İş emri kaydedilir. | `07-is-emri.png` |
| 1.8 | **İncelemeyi başlat**. | Durum **İnceleniyor**, geçmişe satır eklenir. | `08-inceleme.png` |
| 1.9 | **Teklifler**: 2 × Ekran kablosu 199,90 TL + 1 × Montaj 120,00 TL. | Toplam **519,80 TL**. | `09-teklif.png` |
| 1.10 | İlk sürüme ret, yeni sürüm aç, onay kaydet. | Sürüm listesinde ilk tutar ve ret korunur. | `10-teklif-surumleri.png` |
| 1.11 | **Parça stoku**: `KBL-01` için 3 giriş. **Parçalar**: 4 ayırmayı dene, sonra 2 ayır, 1 kullan, kalanı çöz. | 4 adet reddedilir. Sonuçta fiziksel stok 2, kullanılan 1. | `11-stok.png` |
| 1.12 | Boş notla **Onarımı tamamla** dene. Sonra `Ekran kablosu değiştirildi.` ile tamamla. | Boş not reddedilir, ardından **Onarıldı**. | `12-onarim.png` |
| 1.13 | **Kalite kontrol**: *Görüntü kararlılığı* **Kaldı**, bulgu `Görüntü kesintisi sürüyor.` | Teslim reddedilir. | `13-kalite-basarisiz.png` |
| 1.14 | **Atölyeye geri al** → `Konnektör sabitlendi.` ile yeniden onar → tüm adımlar **Geçti**. | Geçmişte iki onarım ve başarısız test birlikte görünür. | `14-yeniden-onarim.png` |
| 1.15 | **Teslim et** → **Teslim fişi PDF**. | Durum **Teslim edildi**. PDF'te onarım notu ve son kalite sonucu var. | `15-teslim-fisi.png` |
| 1.16 | **AI özeti**. | Türkçe özet görünür. Model kapalıysa uygulama hata mesajıyla çalışmaya devam eder. | `16-ai-ozeti.png` |
| 1.17 | **Raporlar** ekranı, **Teslim edilenler** filtresi. Uygulamayı kapatıp aynı dosyayla aç. | Sayılar doğru. Kayıt yeniden açılışta korunur. | `17-rapor-kalicilik.png` |

## 2. Merkezî pilot (PostgreSQL API) · ürün yönü, kısa gösterim

Ön koşul: yerel sentetik PostgreSQL ve API çalışıyor ([Kalıcı sentetik PostgreSQL profili](../MERKEZI_PILOT.md#kalıcı-sentetik-postgresql-profili)). Personellere `set-password` ile sentetik parola atanır ve masaüstü `--central-demo` ile açılır. Parola atanmadıysa API `--demo-tokens`, masaüstü `--central-demo --demo-token` ile açılır ve anahtarlar API konsolundan alınır. Ekran görüntüsüne parola, anahtar veya konsol çıktısı girmemeli.

| # | Yapılacak | Beklenen | Görüntü |
| --- | --- | --- | --- |
| 2.1 | Şube 1 personeli (`e1-staff-1-1`) ile oturum aç → **Yeni kabul**. | Takip numarası döner. | `21-merkezi-kabul.png` |
| 2.2 | **İş kuyruğu** → kaydı aç. | Yalnızca şube 1 kayıtları görünür. | `22-kuyruk.png` |
| 2.3 | **Operasyon**. | Açık iş ve durum sayıları kuyrukla tutarlı. | `23-operasyon.png` |
| 2.4 | **Cihaz / müşteri** → cihaz seç. | Model, seri no `E2-DEMO-001`, `Sentetik Müşteri 1` ve servis geçmişi en yeni önce görünür. | `24-cihaz-dna.png` |
| 2.5 | Geçmişte bir ziyareti seç → **Kaydı aç**. | Ana pencerede aynı takip numarası yüklenir. | `25-cihaz-dna-gecis.png` |
| 2.6 | Şube 2 personeliyle (`e1-staff-1-2`) ikinci pencere aç → **Cihaz / müşteri**. | Yalnızca şube 2 cihazı ve `Sentetik Müşteri 2` görünür. | `26-sube-yetkisi.png` |
| 2.7 | Denetçiyle (`e1-auditor-1-1`) **Cihaz / müşteri**. | "Cihaz ve müşteri bilgilerini görme yetkiniz yok." mesajı. | `27-yetki-reddi.png` |

## 3. Kapanış

- [ ] 5–6 dakikalık demo videosu `docs/teslim/CANLI_DEMO.md` sırasıyla kaydedildi.
- [ ] Görülen hatalar ve ekran görüntüsü klasörü STATUS.md'ye yazıldı.
- [ ] Sentetik prova veritabanı ve geçici klasör silindi. Depoda veritabanı, anahtar veya kişisel bilgi yok.
