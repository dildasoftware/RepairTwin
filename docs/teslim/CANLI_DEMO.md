# RepairTwin AI canlı demo

**Süre 5–6 dakika.** Sentetik müşteri ve cihaz bilgileriyle ilerle. Sunumu teslim bilgisayarında en az bir kez baştan sona prova et.

## Prova hazırlığı

1. Visual Studio 2026’da `RepairTwin.slnx` çözümünü aç. Başlangıç projesini `RepairTwin.Desktop` olarak seç. .NET 10 SDK’yı ve DevExpress 25.2 WinForms anahtarını teslim bilgisayarında doğrula.
2. `ollama list` çıktısında `gemma3:4b` modelini gör. Demo öncesinde bir sentetik notla özet üretip modelin çalıştığını doğrula.
3. Uygulama için yeni bir SQLite dosyası kullan. PowerShell ile proje klasöründen aşağıdaki komutları çalıştır.

```powershell
dotnet restore RepairTwin.slnx
dotnet build RepairTwin.slnx -c Release --no-restore
dotnet test RepairTwin.slnx -c Release --no-build
$demoFolder = Join-Path ([IO.Path]::GetTempPath()) ('RepairTwinDemo-' + [Guid]::NewGuid())
New-Item -ItemType Directory -Path $demoFolder | Out-Null
$env:REPAIRTWIN_DB_PATH = Join-Path $demoFolder 'demo.sqlite'
dotnet run --project src/RepairTwin.Desktop -c Release --no-build
```

## Gösterim sırası

| Süre | Ekrandaki işlem | Kısa anlatım |
| --- | --- | --- |
| 0:00–0:45 | Uygulamayı aç. **Müşteri ekle** ile `Demo Müşteri` ve **Cihaz ekle** ile `Deneme Dizüstü` kaydet. | Müşteri ile cihaz arasında bire çok ilişki var. Marka ve model zorunlu, seri numarası isteğe bağlı. |
| 0:45–1:30 | Cihazı listede seç ve seri numarasını `DEMO-001` olarak düzenle. Servis kaydı açmadan önce eklediğin ikinci bir deneme cihazını sil. | Cihaz üzerinde ekleme, okuma, güncelleme ve silme aynı senaryoda gösteriliyor. |
| 1:30–2:20 | İlk cihazı seç. `Cihaz açılıyor, ekran görüntü vermiyor.` açıklamasıyla kayıt oluştur. Takip numarasıyla ara. **İş emri** sekmesinde bir deneme teknisyeni seç, önceliği belirle ve `Ekran bağlantısı kontrol edilecek.` teşhisini kaydet. Kayıt detayına dönüp **İncelemeyi başlat** düğmesini kullan. | İş emri servis kaydına, atama teknisyen tablosuna bağlanır. Her durum değişikliği kayıt geçmişine eklenir. |
| 2:20–3:10 | Boş onarım notuyla **Onarımı tamamla** düğmesini dene. `Ekran kablosu değiştirildi.` yazıp tekrar kullan. **Kalite kontrol** listesindeki tüm adımlar için **Geçti** seç ve **Kontrolü kaydet**. **Teslim et** işlemini onayla. | `ServiceRequest` izin verilen sırayı denetler. Teslim için son onarıma ait kontroldeki tüm adımlar başarılı olmalıdır. |
| 3:10–4:15 | **AI özeti** düğmesine bas. Çıktıyı göster. | Şikâyet ve onarım notu bu bilgisayardaki Ollama modeline gider. Özet, personele inceleme için gösterilir. |
| 4:15–5:30 | Kayıt detayında geçmişi, sol bölümde açık ve teslim edilen iş sayılarını göster. **Teslim edilenler** filtresini seç. Uygulamayı aynı SQLite yoluyla yeniden aç. GitHub deposunu, README’yi ve test sonucunu göster. | WinForms arayüzü, C# iş kuralları ve EF Core veri erişimi ayrı sorumluluklar taşır. Kayıt yeniden açılışta korunur. |

## Teslimden önce son kontrol

- GitHub bağlantısını ve öğretim elemanı erişimini kontrol et. README’deki kurulum adımlarını teslim bilgisayarında sınayıp doğru sürümü aç.
- Aktif DevExpress anahtarının deneme veya lisans koşulunu teslim bilgisayarında doğrula.
- Rapor kapağındaki öğrenci alanlarını ve sonuç bölümündeki gerçek GitHub adresini tamamla.
- Model açılmazsa uygulama servis kayıtlarını kullanmaya devam eder. Demo sırasında model hatası olursa gerçek sonucu göster ve model hazır olduktan sonra yeniden dene.

## Teklif ve müşteri onayı gösterimi

Onarımı tamamlamadan önce kaydedilmiş iş emrindeki **Teklifler** bölümünü aç. İki adet **Ekran kablosu** için birim fiyatı 199,90 TL, bir adet **Montaj** için birim fiyatı 120,00 TL gir. Toplamın **519,80 TL** olduğunu göster. İlk sürüme ret kaydet, ikinci sürümü aç ve ilk tutarın değişmediğini sürüm listesinden göster. Seçilen son sürüm için onayı kaydettikten sonra onarımı tamamla.

## Kabul bilgileri gösterimi

**Yeni kayıt** sekmesinde bir cihaz seç ve **Kabul bilgileri** bölümünü aç. **Görünür hasar var** seçiliyken notu boş bırakıp **Bilgileri kullan** düğmesine bas. Uyarıyı göster. Ardından `Sol menteşede çatlak` notunu ve `Şarj cihazı` aksesuarını kaydet. Servis kaydı açıldıktan sonra **Kayıt detayı → Kabul bilgileri** bölümünden kayıtlı bilgileri göster.

**Kabul fişi PDF** ile sentetik kabulü bir dosyaya kaydet. Açılan PDF’de takip numarasını, fiziksel durumu ve aksesuarı kontrol et. Teslimden sonra **Teslim fişi PDF** ile onarım notunu, son kalite kontrolünü ve varsa garanti bitişini göster.

## Stok ve kalite kontrol gösterimi

Genişletilmiş provada onarımdan önce **Parça stoku** ekranında `KBL-01` kodlu **Ekran kablosu** için üç adet giriş yap. Kaydedilmiş iş emrinde **Parçalar** düğmesine bas. Dört adet ayırmayı dene ve kullanılabilir stoğun aynı kaldığını göster. İki adet ayırıp birini **Kullan** ile tüket, kalan rezervasyonu çöz. Fiziksel stok iki, bu işte kullanılan adet bir görünür.

İş emrinin kategorisini onarım öncesinde **Görüntü** olarak seç. İlk onarımdan sonra **Görüntü kararlılığı** satırında **Kaldı** seç ve `Görüntü kesintisi sürüyor.` bulgusunu kaydet. Diğer adımları da sonuçlandır. Teslimin reddedildiğini göster. Kalite penceresinde **Atölyeye geri al** düğmesine bas. Kayıt detayında `Konnektör sabitlendi.` notuyla yeni onarımı tamamla. Başarılı ikinci kontrolü kaydet ve geçmişte ilk onarım ile başarısız testin durduğunu göster. Teslimi onayla.

## Garanti ve tekrar eden arıza gösterimi

İlk kaydın iş emrinde onarımdan önce **Görüntü** kategorisini seç. Teslimden sonra **Cihaz geçmişi** bölümünde ileri bir garanti bitiş günü kaydet. Aynı cihaz için yeni kabul aç ve iş emrine yine **Görüntü** kategorisini ver. Yeni kaydın **Cihaz geçmişi** ekranında önceki onarımı seçip sentetik bir gerekçeyle bağla. **Raporlar** ekranında iki kabul ve bir tekrar gösterildiğini, tekrar kaydının önceki onarım numarasını taşıdığını kontrol et.

Tekrar satırını seç ve **Tekrarı AI ile incele** düğmesine bas. Kaynak numaralarını ve modelin önerdiği kontrolü göster. Gözlemi kayıtlarla karşılaştır, doğrulanması gereken öneriyi personelin değerlendirdiğini açıkla.
