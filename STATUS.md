# RepairTwin AI — Güncel durum

**9 Aralık 2026 · Aşama 1 servis kabulü çalışıyor**

- Beş fiziksel sayfalık orijinal föy okundu. Kaynak `C:\Users\hp\Downloads\Donem_Projesi_Foyu.pdf`. Zorunlu koşullar ve beklenen kanıtlar [föy eşlemesinde](docs/TRACEABILITY.md), ilk mimari ve iş kuralları [akademik sürüm tasarımında](docs/DESIGN.md) kayıtlı.
- **RT-002 tamamlandı.** [C# iş kuralları](src/RepairTwin.Core/ServiceIntake.cs), [EF Core SQLite veri katmanı](src/RepairTwin.Data/RepairTwinDbContext.cs) ve ilk migration eklendi. Müşteri ve cihaza bağlı servis kaydı takip numarasıyla açılıp bulunabiliyor. `Alındı → İnceleniyor` geçişi tarihçeyle birlikte kaydediliyor.
- **RT-003 tamamlandı.** [DevExpress servis ekranı](src/RepairTwin.Desktop/IntakeForm.cs) müşteri ve cihaz ekleme, kayıt açma, takip numarasıyla arama, incelemeyi başlatma ve durum geçmişini gösterme işlemlerini sunuyor.
- **RT-004 uygulandı.** Cihaz bilgileri güncellenebiliyor ve servis kaydı olmayan cihazlar silinebiliyor. Geçmişi olan cihazlar korunuyor. Teslim hedefi **14 Aralık 2026**, son gün **16 Aralık 2026**. [Teslim takvimi](ROADMAP.md#akademik-teslim-takvimi--aralık-2026)
- Yerel Git deposu `main` dalıyla başlatıldı. GitHub’daki erişim, uygulama içi yapay zekâ, yazılı rapor ve canlı demo ilerideki teslim işleri.

## Son doğrulama

- DevExpress WinForms Grid `25.2.12` resmi NuGet kaynağından geri yüklendi. .NET SDK `10.0.401` ile çözüm sıfır hatayla derlendi. Derlemede DevExpress’in `DX1000` ve `DX1001` lisans uyarıları çıktı.
- Test projesinde 13 test geçti. Cihaz düzenleme, geçersiz düzenlemenin reddi, bağlantısız cihazı silme ve bağlı cihazın tarihçesini koruma SQLite üzerinde doğrulandı.
- Windows ekranında geçici bir veritabanıyla müşteri ve cihaz eklendi. Boş arıza açıklaması reddedildi. `RT-000001` açıldı, aramayla bulundu ve inceleme başlatıldı. Uygulama kapatılıp aynı dosyayla yeniden açıldığında kayıt `İnceleniyor` durumunda ve her iki tarihçe satırıyla göründü.

## Araç zinciri

- **RT-001 kısmen doğrulandı.** WinForms ve DevExpress ekranı `.NET 10` ile Windows’ta derlendi ve çalıştı. Yerel denetimde Visual Studio Community 2022 `17.14.36518.9` görüldü. Föydeki Visual Studio 2026 ortamında açılış ve Designer kontrolü açık. [Visual Studio sürüm tablosu](https://learn.microsoft.com/visualstudio/releases/2026/servicing-vs) · [DevExpress sistem gereksinimleri](https://docs.devexpress.com/WindowsForms/8092/prerequisites)
- Uygulama açılışındaki DevExpress bildirimi yerel denemenin **16 Aralık 2026** tarihinde sona ereceğini gösterdi. Akademik teslim ortamı için geçerli DevExpress anahtarı ve Visual Studio 2026 kurulumu gerekiyor. [DevExpress lisans kurulumu](https://docs.devexpress.com/GeneralInformation/405494/trial-register/set-up-your-dev-express-license-key?v=25.2)

## Sıradaki görev — RT-005

İncelenen servis kaydını onarım notuyla tamamla ve müşteriye teslim et. Tarihçeyi koru ve eski SQLite dosyasının yeni şemayla açıldığını doğrula.
