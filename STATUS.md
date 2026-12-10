# RepairTwin AI — Güncel durum

**10 Aralık 2026 · Garanti, cihaz geçmişi ve atölye raporları eklendi**

- Beş fiziksel sayfalık orijinal föy okundu. Kaynak `C:\Users\hp\Downloads\Donem_Projesi_Foyu.pdf`. Zorunlu koşullar ve beklenen kanıtlar [föy eşlemesinde](docs/TRACEABILITY.md), ilk mimari ve iş kuralları [akademik sürüm tasarımında](docs/DESIGN.md) kayıtlı.
- **RT-002 tamamlandı.** [C# iş kuralları](src/RepairTwin.Core/ServiceIntake.cs), [EF Core SQLite veri katmanı](src/RepairTwin.Data/RepairTwinDbContext.cs) ve ilk migration eklendi. Müşteri ve cihaza bağlı servis kaydı takip numarasıyla açılıp bulunabiliyor. `Alındı → İnceleniyor` geçişi tarihçeyle birlikte kaydediliyor.
- **RT-003 tamamlandı.** [DevExpress servis ekranı](src/RepairTwin.Desktop/IntakeForm.cs) müşteri ve cihaz ekleme, kayıt açma, takip numarasıyla arama, incelemeyi başlatma ve durum geçmişini gösterme işlemlerini sunuyor.
- **RT-004 uygulandı.** Cihaz bilgileri güncellenebiliyor ve servis kaydı olmayan cihazlar silinebiliyor. Geçmişi olan cihazlar korunuyor. Teslim hedefi **14 Aralık 2026**, son gün **16 Aralık 2026**. [Teslim takvimi](ROADMAP.md#akademik-teslim-takvimi--aralık-2026)
- **RT-005 uygulandı.** Servis kaydı onarım notuyla tamamlanabiliyor ve onayla teslim edilebiliyor. İlk SQLite şemasıyla açılmış kayıt, yükseltmeden sonra eski durum geçmişiyle kullanılabiliyor.
- **RT-006 doğrulandı.** Kayıt detayındaki AI özeti, yerel Ollama ve `gemma3:4b` modelini kullanıyor. Şikâyet ve onarım notu dışında servis verisi eklenmiyor. Sentetik şikâyet ve onarım notundan Türkçe özet üretildi, ardından Release masaüstü uygulamasında **AI özeti** düğmesiyle aynı akış çalıştırıldı.
- **RT-007 için rapor ve demo dosyaları hazırlandı.** Yereldeki `docs/teslim/RepairTwin_AI_Proje_Raporu.docx`, föydeki sekiz içeriği ve gerçek uygulama ekranlarından iki görseli içerir. Word önizlemesinde beş sayfa incelendi. Kapakta ad ve soyad bulunuyor. Öğrenci numarası ve GitHub adresi alanları açık. [Canlı demo akışı](docs/teslim/CANLI_DEMO.md) sentetik kayıtla 5–6 dakikalık provayı tarif eder.
- **RT-008 uygulandı.** Atölye iş listesi ve üç iş sayacı eklendi. İş emri, sorumlu teknisyen, öncelik, hedef tarih ve teşhisle servis kaydına bağlanıyor. Teslim raporu önceki uygulama sürümünü gösteriyor. Yeni atölye ekran görüntüleri ve veri modeli teslim revizyonunda rapora eklenecek.
- **RT-009 uygulandı.** [Teklifler](src/RepairTwin.Desktop/QuoteForm.cs) iş emrindedir. Kalemler ve müşteri kararları sürümle birlikte saklanır. Son teklif onay bekliyorsa veya reddedildiyse onarım tamamlanamaz. Teklif açılmamış kayıtların servis akışı normal ilerler. Teslim raporuna teklif modeli ve ekranı da eklenecek.
- **RT-010 uygulandı.** [Parça kataloğu](src/RepairTwin.Desktop/InventoryForm.cs), stok girişi, iş emrine ayırma, çözme, tüketim ve iade hareketleri eklendi. Açık rezervasyon onarımın tamamlanmasını engeller. [Kalite kontrol](src/RepairTwin.Desktop/QualityForm.cs) geçmişi saklanır. Son kontrol başarılı olduğunda teslim edilebilir. `AddInventoryAndQualityChecks` migration’ı önceki servis kayıtlarını korur.
- **RT-011 uygulandı.** [Cihaz geçmişi](src/RepairTwin.Desktop/ServiceHistoryForm.cs) önceki kayıtları ve onarım notlarını listeler. Teslim edilmiş onarımın garanti bitişi ile sonraki açık kabulün gerekçeli garanti bağlantısı saklanır. [Atölye raporları](src/RepairTwin.Desktop/WorkshopReportForm.cs) model ve arıza kategorisine göre kabulleri ve önceki onarımı gösterir. Açık iş, gecikme, dönem teslimi ve ortalama teslim süresi hesaplanır.

## Son doğrulama

- DevExpress WinForms Grid `25.2.12` resmi NuGet kaynağından geri yüklendi. .NET SDK `10.0.401` ile çözüm sıfır hatayla derlendi. Derlemede DevExpress’in `DX1000` ve `DX1001` lisans uyarıları çıktı.
- Release derlemesi sıfır hatayla tamamlandı ve **16 test geçti**. Cihaz düzenleme ve silme, kayıt geçmişinin korunması, eski SQLite sürümünden geçiş, onarım, teslim, AI istek içeriği ve boş model yanıtı doğrulandı.
- `2864c91` kod sürümü temiz bir yerel Git klonuna alındı. Yerel önbellekten paket geri yükleme, Release derleme ve 16 test başarılı oldu. Derlemede iki DevExpress lisans uyarısı çıktı.
- Atölye değişiklikleriyle **19 test geçti**. İş emri, teknisyen ilişkisi, gecikme sınırı, eski düzenlemenin reddi ve onarım sonrasında kaydın korunması test edildi. Windows ekranında önceki SQLite dosyasının kopyası açıldı, deneme teknisyeni ve teşhis kaydedildi, atama iş listesinde göründü.
- Ayrı bir çıktı klasöründe Release derlemesi sıfır hatayla tamamlandı ve **24 test geçti**. SQLite testleri 519,80 TL tutarı, ret ve yeni sürüm geçmişini, ikinci kararı reddetmeyi ve onaysız son teklifin onarımı engellemesini doğruladı. Windows’ta sentetik dosya açıldı, 519,80 TL görüntülendi ve ilk sürümün müşteri onayı kaydedildi. Masaüstünde yeni sürüm turu kullanıcı tarafından durduruldu.
- Windows ekranında geçici bir veritabanıyla müşteri ve cihaz eklendi. Boş arıza açıklaması reddedildi. `RT-000001` açıldı, aramayla bulundu ve inceleme başlatıldı. Uygulama kapatılıp aynı dosyayla yeniden açıldığında kayıt `İnceleniyor` durumunda ve her iki tarihçe satırıyla göründü.
- Ayrı çıktı klasöründe yerel paket önbelleğiyle `dotnet restore`, `dotnet build -c Release --no-restore` ve `dotnet test -c Release --no-restore --no-build` çalıştırıldı. Derleme sıfır hata ve iki DevExpress lisans uyarısıyla tamamlandı. **26 test geçti.** Yetersiz stok, iş emri bazında tüketim ve iade, açık rezervasyon, başarısız kontrolde teslimin engellenmesi, tekrar kontrol ve eski SQLite şemasından yükseltme doğrulandı. Yeni ekranların etkileşimli Windows provası bekliyor.
- `dotnet ef migrations add AddWarrantiesAndFaultCategories` migration’ı üretti. EF CLI `10.0.3`, çalışma zamanı `10.0.12`. `dotnet build -c Release --no-restore` sıfır hatayla tamamlandı. `dotnet test -c Release --no-restore --no-build` ile **28 test geçti**. Farklı cihaz, teslimden önce kabul, süre dışı kabul, çift garanti bağlantısı, dönem sınırı, kategorisiz kayıt ve dönem dışında kalan önceki onarım test edildi. Rapordaki ve geçmişteki ekran işlemleri Windows demosunda açık.

## Araç zinciri

- **RT-001 kısmen doğrulandı.** WinForms ve DevExpress ekranı `.NET 10` ile Windows’ta derlendi ve çalıştı. Yerel denetimde Visual Studio Community 2022 `17.14.36518.9` görüldü. Föydeki Visual Studio 2026 ortamında açılış ve Designer kontrolü açık. [Visual Studio sürüm tablosu](https://learn.microsoft.com/visualstudio/releases/2026/servicing-vs) · [DevExpress sistem gereksinimleri](https://docs.devexpress.com/WindowsForms/8092/prerequisites)
- DevExpress deneme bildirimi önce 16 Aralık, 10 Aralık’taki açılışta 17 Aralık 2026 tarihini gösterdi. Akademik teslim son günü 16 Aralık. Teslim ortamında geçerli DevExpress anahtarı ve Visual Studio 2026 kurulumu doğrulanacak. [DevExpress lisans kurulumu](https://docs.devexpress.com/GeneralInformation/405494/trial-register/set-up-your-dev-express-license-key?v=25.2)
- Son kontrolde Visual Studio 2022 görüldü. DevExpress anahtarı varsayılan dosya veya ortam değişkenlerinde bulunmadı. Yerel depoya GitHub uzak deposu eklenmemiş.

## Sıradaki geliştirme — RT-012

Raporda seçilen tekrar ve ona dayanak olan önceki onarım için yerel modelle kanıta dayalı inceleme üret. Kaynak numaralarını ekranda tut ve servis kayıtlarını rapor işleminin yan etkilerinden koru.

Teslim için Visual Studio 2026, geçerli DevExpress anahtarı, GitHub erişimi ve güncellenmiş rapor açık kalıyor.
