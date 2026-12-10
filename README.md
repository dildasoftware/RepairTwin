# RepairTwin AI

RepairTwin AI, teknik serviste cihaz kabulünü, iş emrini ve onarımdan teslime kadar yapılan işlemleri takip eden bir C# masaüstü uygulamasıdır. Nesne Tabanlı Programlama dönem projesi için geliştirilen uygulama, DevExpress arayüzü, SQLite veritabanı ve Ollama üzerinden yerel AI özeti kullanır.

## Geliştirme durumu

Atölye ekranı müşteri ve cihaz kaydını, iş emrini ve kabulden teslime durum geçmişini birlikte gösterir. Açık işler, geciken onarımlar ve teslim edilmiş kayıtlar filtrelenebilir. Güncel doğrulamalar ve sıradaki işler [STATUS.md](STATUS.md) içinde.

Kurumsal ürün dönüşümü için [mevcut durum denetimi ve onay bekleyen tasarım](docs/DESIGN.md#kurumsal-dönüşüm), [29 gereksinimin kabul ölçütleri](docs/TRACEABILITY.md#kurumsal-gereksinim-matrisi) ve [aşamalı yol haritası](ROADMAP.md#kurumsal-yol-haritası) bulunur. Aşağıdaki komutlar çalışan yerel sürüme aittir.

## Derleme ve ilk senaryoyu doğrulama

Windows’ta .NET 10 SDK, Visual Studio 2026’nın .NET masaüstü geliştirme iş yükü ve DevExpress WinForms 25.2 lisansı veya deneme anahtarı kullanılır. DevExpress paketleri resmi NuGet kaynağından geri yüklenir. Lisans yapılandırması makinede yapılır. [DevExpress lisans kurulumu](https://docs.devexpress.com/GeneralInformation/405494/trial-register/set-up-your-dev-express-license-key?v=25.2)

Proje klasöründe şu komutları çalıştır.

```powershell
dotnet restore RepairTwin.slnx
dotnet build RepairTwin.slnx --no-restore
dotnet test RepairTwin.slnx --no-build
dotnet run --project src/RepairTwin.Desktop --no-build
```

Uygulama ilk açılışta `%LocalAppData%\RepairTwin\repairtwin.sqlite` dosyasını hazırlar. Ayrı bir deneme veritabanı için çalıştırmadan önce `REPAIRTWIN_DB_PATH` ortam değişkenine bir dosya yolu ver. Test projesi sentetik verilerle geçici bir SQLite dosyası kullanır.

İlk kayıt için **Müşteri ekle** ve **Cihaz ekle** işlemlerini yap. Arıza açıklamasını girip **Servis kaydı aç** düğmesine bas. Oluşturulan takip numarasıyla kaydı bulabilir, **İncelemeyi başlat** düğmesiyle durumunu güncelleyebilirsin.

Servis kaydını açmadan önce **Kabul bilgileri** ile cihazın fiziksel durumunu ve teslim alınan aksesuarları girebilirsin. Görünür hasar seçilirse açıklama gerekir. Kayıt açıldıktan sonra bu bilgiler cihazın o kabulüne ait olur ve **Kayıt detayı → Kabul bilgileri** bölümünde okunur.

İncelenen kayıtta yapılan işlemi **Onarım notu** alanına yazıp **Onarımı tamamla** düğmesine bas. **Kalite kontrol** ekranındaki her adım için bir sonuç seç ve kontrolü kaydet. Bir adım başarısızsa bulguyu yaz ve **Atölyeye geri al** ile yeni onarıma başla. Her onarımın notu ve testleri kalite ekranındaki geçmişte görünür. Son onarımın kontrolü başarılıysa **Teslim et** ile işlemi doğrula.

**Yeni kayıt** sekmesinde bir cihaz seçip model ve seri numarasını düzenleyebilirsin. **Cihazı sil** işlemi, servis geçmişi bulunmayan cihazlarda onay alarak uygulanır.

Bir servis kaydını seçip **İş emri** sekmesini aç. Teknisyen ekle veya seç. Önceliği, isteğe bağlı hedef tarihi ve teşhis notunu kaydet. Geciken onarımlar, hedef tarihi geçmiş ve onarımı tamamlanmamış kayıtları içerir.

Kaydedilmiş iş emrinde **Teklifler** bölümünü aç. Parça ve işçilik kalemlerini ekle. Adet ve birim fiyattan hesaplanan toplamı kontrol edip teklifi kaydet. Müşteri yanıtını **Onayı kaydet** veya **Reddi kaydet** ile işle. Geçmiş sürümleri listeden açabilir, son teklifin kararı kaydedildikten sonra yeni sürüm hazırlayabilirsin. Teklif varsa onarımın tamamlanması için son sürüm onaylı olmalıdır.

**Parça stoku** ekranında benzersiz kodla parça ekle ve stok girişi yap. Kaydedilmiş iş emrindeki **Parçalar** ekranında kullanılabilir stoktan parça ayır, ayrılan parçayı kullan veya rezervasyonu çöz. İş emri açıkken kullanılan parça stoğa iade edilebilir. Onarımı tamamlamadan önce kalan rezervasyonları çöz veya kullan. Bir parça seçildiğinde son 100 hareketi, iş emri ekranında ise o işe ayrılan ve kullanılan adetleri görebilirsin.

Kayıt detayındaki **Cihaz geçmişi** bölümünde önceki servis kayıtlarını ve onarım notlarını incele. Teslim edilmiş bir onarım için garanti bitiş gününü kaydet. Daha sonraki bir kabulde uygun önceki onarımı seçip gerekçesiyle garanti bağlantısı kur.

İş emrinde arıza kategorisi seçersen **Raporlar** ekranı kabulleri cihaz modeli ve kategoriye göre gruplar. Tekrar sayısı, aynı cihaz ve kategoride kabulden önce teslim edilmiş bir onarım bulunan kayıtları içerir. Alt liste önceki onarımın takip numarasını gösterir. Açık ve geciken işler güncel duruma, teslim sayısı ve ortalama teslim süresi seçili dönemdeki teslimlere göre hesaplanır.

## Yerel AI özeti

Ollama çalışırken `gemma3:4b` modelini hazır bulundur. Model yoksa `ollama pull gemma3:4b` ile indirilebilir. Bir servis kaydının detayında **AI özeti** düğmesine bas. Yerel model yalnızca şikâyet ve onarım notunu alır. Rapor ve canlı demo için sentetik kayıt kullan ve modelin özetini kontrol et. [Ollama Windows belgeleri](https://docs.ollama.com/windows)

**Raporlar** ekranında önceki onarım numarası bulunan bir kayıt seçip **Tekrarı AI ile incele** düğmesine bas. Yerel model seçili iki kaydın teknik notlarını karşılaştırır ve doğrulanabilecek kontroller önerir. Ekran kaynak takip numaralarını gösterir. Rapor, model çalışmadığında da görüntülenebilir.

| Belge | İçerik |
| --- | --- |
| [PROJECT_CONTEXT.md](PROJECT_CONTEXT.md) | Önceki görüşmeler, ürün kapsamı ve teknik karar adayları |
| [ROADMAP.md](ROADMAP.md) | Geliştirme aşamaları, ilk senaryo ve kabul ölçütleri |
| [docs/DESIGN.md](docs/DESIGN.md) | Sınıf ve veri ilişkileri, OOP uygulaması ve servis kuralları |
| [docs/TRACEABILITY.md](docs/TRACEABILITY.md) | Dönem projesi föyü ile planlanan iş ve kanıt eşlemesi |
| [docs/teslim/CANLI_DEMO.md](docs/teslim/CANLI_DEMO.md) | Kurulum provası ve canlı demo sırası |
| [AGENTS.md](AGENTS.md) | Codex ve projeyi devralan ajanların çalışma kuralları |
