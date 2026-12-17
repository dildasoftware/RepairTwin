# RepairTwin AI

RepairTwin AI, teknik serviste cihaz kabulünü, iş emrini ve onarımdan teslime kadar yapılan işlemleri takip eden bir C# masaüstü uygulamasıdır. Nesne Tabanlı Programlama dönem projesi için geliştirilen uygulama, DevExpress arayüzü, SQLite veritabanı ve Ollama üzerinden yerel AI özeti kullanır.

Kaynak kod deposu: [dildasoftware/RepairTwin](https://github.com/dildasoftware/RepairTwin). Akademik yerel WinForms/SQLite profili korunurken, sentetik kurumsal denemede ASP.NET Core API ve PostgreSQL kullanılır.

## Geliştirme durumu

Atölye ekranı müşteri ve cihaz kaydını, iş emrini ve kabulden teslime durum geçmişini birlikte gösterir. Açık işler, geciken onarımlar ve teslim edilmiş kayıtlar filtrelenebilir. Güncel doğrulamalar ve sıradaki işler [STATUS.md](STATUS.md) içinde.

Kurumsal ürün dönüşümü için [mevcut durum denetimi ve onaylanan tasarım](docs/DESIGN.md#kurumsal-dönüşüm), [29 gereksinimin kabul ölçütleri](docs/TRACEABILITY.md#kurumsal-gereksinim-matrisi) ve [aşamalı yol haritası](ROADMAP.md#kurumsal-yol-haritası) bulunur.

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

**Kayıt detayı → Kabul fişi PDF** seçili kaydın takip numarası, müşteri, cihaz ve fiziksel kabul bilgilerini A4 belgeye aktarır. Teslim kaydedildikten sonra **Teslim fişi PDF** ile son onarım, son onarıma ait kalite kontrolü ve varsa garanti bitişi de belgede yer alır. Dosyayı kaydedeceğin yer Windows kaydetme penceresinden seçilir.

İncelenen kayıtta yapılan işlemi **Onarım notu** alanına yazıp **Onarımı tamamla** düğmesine bas. **Kalite kontrol** ekranındaki her adım için bir sonuç seç ve kontrolü kaydet. Bir adım başarısızsa bulguyu yaz ve **Atölyeye geri al** ile yeni onarıma başla. Her onarımın notu ve testleri kalite ekranındaki geçmişte görünür. Son onarımın kontrolü başarılıysa **Teslim et** ile işlemi doğrula.

**Kayıt detayı → Kaydı kapat** ile uygun durumdaki işi gerekçeli olarak iptal et veya onarılamaz olarak işaretle. İşin açık parça rezervasyonları aynı anda çözülür. Kullanılmış parçalar kayıtta kalır. Kayıt yeniden açıldığında **Kapanış notu** gerekçeyi gösterir.

**Yeni kayıt** sekmesinde bir cihaz seçip model ve seri numarasını düzenleyebilirsin. **Cihazı sil** işlemi, servis geçmişi bulunmayan cihazlarda onay alarak uygulanır.

Bir servis kaydını seçip **İş emri** sekmesini aç. Teknisyen ekle veya seç. Önceliği, isteğe bağlı hedef tarihi ve teşhis notunu kaydet. Geciken onarımlar, hedef tarihi geçmiş ve onarımı tamamlanmamış kayıtları içerir.

Kaydedilmiş iş emrinde **Teklifler** bölümünü aç. Parça ve işçilik kalemlerini ekle. Adet ve birim fiyattan hesaplanan toplamı kontrol edip teklifi kaydet. Müşteri yanıtını **Onayı kaydet** veya **Reddi kaydet** ile işle. Geçmiş sürümleri listeden açabilir, son teklifin kararı kaydedildikten sonra yeni sürüm hazırlayabilirsin. Teklif varsa onarımın tamamlanması için son sürüm onaylı olmalıdır.

**Parça stoku** ekranında benzersiz kodla parça ekle ve stok girişi yap. Kaydedilmiş iş emrindeki **Parçalar** ekranında kullanılabilir stoktan parça ayır, ayrılan parçayı kullan veya rezervasyonu çöz. İş emri açıkken kullanılan parça stoğa iade edilebilir. Onarımı tamamlamadan önce kalan rezervasyonları çöz veya kullan. Bir parça seçildiğinde son 100 hareketi, iş emri ekranında ise o işe ayrılan ve kullanılan adetleri görebilirsin.

Stok kataloğunda bir parça seçip **İkmal eşiği** gir. Kullanılabilir adet, fiziksel stoktan ayrılan adedin düşülmesiyle hesaplanır. Kullanılabilir adet eşiğe ulaşırsa **Yalnız kritik stok** filtresi parçayı listeler. Takibi kaldırmak için eşik penceresindeki seçimi kapat.

Kayıt detayındaki **Cihaz geçmişi** bölümünde önceki servis kayıtlarını ve onarım notlarını incele. Teslim edilmiş bir onarım için garanti bitiş gününü kaydet. Daha sonraki bir kabulde uygun önceki onarımı seçip gerekçesiyle garanti bağlantısı kur.

İş emrinde arıza kategorisi seçersen **Raporlar** ekranı kabulleri cihaz modeli ve kategoriye göre gruplar. Tekrar sayısı, aynı cihaz ve kategoride kabulden önce teslim edilmiş bir onarım bulunan kayıtları içerir. Alt liste önceki onarımın takip numarasını gösterir. Açık ve geciken işler güncel duruma, teslim sayısı ve ortalama teslim süresi seçili dönemdeki teslimlere göre hesaplanır.

## E1 sentetik servis kabulü API’si

Masaüstü uygulamasından bağımsız bir terminalde aşağıdaki komutla .NET 10 API denemesini başlat. Varsayılan SQLite profili her açılışta şirket `1` için iki sentetik şube oluşturur. Her şubeye bir personel, bir müşteri ve bir cihaz atanır. Konsol `http://127.0.0.1:<port>` adresini ve sentetik personelin şube ve cihaz numarasını gösterir. Oturuma özel Bearer anahtarları gizli bilgi olduğu için yalnızca `--demo-tokens` bayrağıyla yazılır. Bellek içi SQLite kayıtları ve anahtarlar oturum sona erdiğinde kaybolur.

```powershell
dotnet run --project src/RepairTwin.Api -- --demo-tokens
```

İkinci bir terminalde portu ve şube 1 için konsolda gösterilen anahtarı gir. Aynı personel anahtarıyla bir kabul oluşturup takip numarasıyla sorgula.

```powershell
$base = 'http://127.0.0.1:<port>'
$path = '/api/companies/1/branches/1/service-requests'
$headers = @{ Authorization = 'Bearer <şube 1 anahtarı>' }
$body = @{ deviceId = 1; faultDescription = 'Ekran açılmıyor' } | ConvertTo-Json
$created = Invoke-RestMethod "$base$path" -Method Post -Headers $headers -ContentType 'application/json; charset=utf-8' -Body $body
Invoke-RestMethod "$base$path/$($created.trackingNumber)" -Headers $headers
```

| İstek | Sonuç |
| --- | --- |
| `POST` ile şubede kabul | `201 Created`, takip numarası ve şube kapsamlı `Location` başlığı |
| `GET` ile şubede takip numarası sorgusu | `200 OK`, şikâyet, kabul zamanı, durum, varsa fiziksel kabul bilgisi ve durum geçmişi |
| Geçersiz kabul bilgisi | `400 Bad Request` |
| Eksik ya da geçersiz Bearer anahtarı | `401 Unauthorized` |
| Personelin atanmadığı bir şirket veya şube adresi | `403 Forbidden` |
| Yetkili şube adresinde kapsam dışı ya da bulunamayan cihaz veya takip numarası | `404 Not Found` |

İsteğe bağlı `condition` alanı `appearance`, `accessories` ve `note` içerir. `appearance` için `NotInspected`, `NoVisibleDamage`, `VisibleWear` ve `VisibleDamage` değerleri kullanılır. `VisibleDamage` için not zorunludur. [Yerel HTTP testleri](tests/RepairTwin.Tests/ServiceIntakeApiTests.cs)

### Kalıcı sentetik PostgreSQL profili

Yerel PostgreSQL’de `repairtwin_e1_demo` gibi `repairtwin_e1_` önekli boş bir veritabanı oluştur. PowerShell 7’de o veritabanının bağlantı dizesini gir ve API’yi başlat. API ilk açılışta `repairtwin_e1` şemasını, iki şubeyi ve sentetik üyelikleri oluşturur. Yukarıdaki HTTP komutları aynı şekilde çalışır. API yeniden başlatıldığında kayıtlar ve üyelikler korunur. Personel oturum anahtarları yeniden üretilir.

**Parolayla giriş (ADR-001).** PostgreSQL profilinde personel kalıcı parolayla giriş yapar. Parolayı bağlantı dizesi tanımlıyken atayın; komut parolayı maskeli ve iki kez sorar, ekrana ya da komut geçmişine yazmaz. Parola değişince personelin açık oturumları kapanır. [Karar belgesi](docs/security/ADR-001-authentication.md)

```powershell
dotnet run --project src/RepairTwin.Api -- set-password e1-staff-1-1
```

```powershell
$env:REPAIRTWIN_E1_POSTGRES = Read-Host -MaskInput 'Yerel sentetik veritabanı bağlantı dizesi'
dotnet run --project src/RepairTwin.Api
Remove-Item Env:REPAIRTWIN_E1_POSTGRES
```

PostgreSQL profili her yeni kabulü ve denetim kaydını birlikte kaydeder. Şube 1’de önce `e1-staff-1-1` anahtarıyla kabulü oluştur. Sonra aynı şubedeki `e1-auditor-1-1` anahtarıyla denetim kaydını sorgula. Kabul personeli için `intake.create`, denetim personeli için `intake.audit.read` izni gerekir. Rol veya şube yetkisi eksikse ilgili istek `403 Forbidden` döndürür. Önceki şema sürümündeki kabuller korunur. Denetim kaydı, ikinci şema sürümünden itibaren yapılan kabuller için oluşur.

```powershell
$auditHeaders = @{ Authorization = 'Bearer <e1-auditor-1-1 anahtarı>' }
Invoke-RestMethod "$base$path/$($created.trackingNumber)/audit" -Headers $auditHeaders
```

PostgreSQL profilinde güvenli tekrar için kabul isteğine `Idempotency-Key` başlığını ekle. Anahtar aynı şirket, şube ve personel kapsamında değerlendirilir. Aynı anahtar ve aynı kabul alanları, eşzamanlı gelse de aynı takip numarasını ve `201 Created` yanıtını verir. Aynı anahtarla farklı bir kabul verisi `409 Conflict` döndürür. Anahtar 1–128 ASCII harf, rakam, `.`, `_`, `:` veya `-` içerebilir. Anahtarsız istekler mevcut kabul davranışını kullanır. [Tekrar testleri](tests/RepairTwin.Tests/PostgreSqlIntakeIdempotencyTests.cs)

```powershell
$headers['Idempotency-Key'] = [guid]::NewGuid().ToString('N')
$created = Invoke-RestMethod "$base$path" -Method Post -Headers $headers -ContentType 'application/json; charset=utf-8' -Body $body
```

PostgreSQL profilinde `intake.inspect` izni olan personel, kabulü incelemeye almak için takip adresini önce `GET` ile okur. Dönen güçlü `ETag` değeri aynı adresteki `PATCH` isteğinin `If-Match` başlığına eklenir. Başarılı istek `204` ve yeni `ETag` döndürür. Eski etiket `412`, eksik başlık `428`, geçerli etiketle tekrarlanan geçersiz durum geçişi `409` döndürür. [İnceleme testleri](tests/RepairTwin.Tests/PostgreSqlInspectionVersionTests.cs)

```powershell
$intakeUrl = "$base$path/$($created.trackingNumber)"
$current = Invoke-WebRequest $intakeUrl -Headers $headers
$inspectionHeaders = @{ Authorization = $headers.Authorization; 'If-Match' = [string]$current.Headers.ETag }
Invoke-WebRequest $intakeUrl -Method Patch -Headers $inspectionHeaders -ContentType 'application/json' -Body '{"status":"UnderInspection"}'
```

PostgreSQL testleri için ayrı, yerel bir sentetik kümenin `postgres` veritabanına bağlan. Test kullanıcısına veritabanı oluşturma yetkisi ver. Her test kendi `repairtwin_e1_` önekli veritabanını oluşturup kaldırır. Bağlantı değişkeni verilmediğinde PostgreSQL testleri atlanır ve varsayılan çözüm testleri çalışır. [Şema](src/RepairTwin.Api/PostgreSql/001_branch_intake.sql) · [Denetim testleri](tests/RepairTwin.Tests/PostgreSqlAcceptanceAuditTests.cs)

```powershell
$env:REPAIRTWIN_E1_POSTGRES_TEST = Read-Host -MaskInput 'Yerel sentetik kümenin postgres bağlantısı'
dotnet test RepairTwin.slnx -c Release
Remove-Item Env:REPAIRTWIN_E1_POSTGRES_TEST
```

### E1 sentetik SQLite aktarım provası

Yerel sentetik PostgreSQL bağlantısı `REPAIRTWIN_E1_POSTGRES_TEST` ile verildiğinde aşağıdaki testler kendi SQLite kaynak dosyasını ve boş PostgreSQL hedefini oluşturur. Kaynak salt okunur açılır. Cihaz eşlemesi, kayıt kimliği, şube, kabul zamanı ve fiziksel kabul alanları karşılaştırılır. Testler başarılı aktarımı, commit öncesi geri almayı ve ikinci cihaz eşlemesi geçersiz olduğunda toplu geri almayı kapsar. [Prova testleri](tests/RepairTwin.Tests/PostgreSqlIntakeTransferTests.cs)

```powershell
dotnet test RepairTwin.slnx -c Release --filter FullyQualifiedName~PostgreSqlIntakeTransferTests
```

### E1 PostgreSQL yedekten geri yükleme provası

Yerel sentetik PostgreSQL bağlantısını `REPAIRTWIN_E1_POSTGRES_TEST` ile ayarla. `REPAIRTWIN_E1_POSTGRES_TOOLS` değişkenine `pg_dump` ve `pg_restore` araçlarının bulunduğu klasörü ver. Test, iki ayrı veritabanı oluşturur. Özel biçimde aldığı uygulama şeması yedeğini boş hedefe tek işlemde geri yükler ve uygulama verilerini hedef API başlamadan önce karşılaştırır. [Geri yükleme testi](tests/RepairTwin.Tests/PostgreSqlBackupRestoreTests.cs) · [pg_restore seçenekleri](https://www.postgresql.org/docs/18/app-pgrestore.html)

```powershell
$env:REPAIRTWIN_E1_POSTGRES_TOOLS = 'C:\Program Files\PostgreSQL\18\bin'
dotnet test RepairTwin.slnx -c Release --filter FullyQualifiedName~PostgreSqlBackupRestoreTests
```

## E2 merkezî masaüstü pilotu

Yukarıdaki sentetik PostgreSQL profiliyle API’yi yerelde başlat. Aynı bilgisayarda masaüstünü ayrı pilot seçeneğiyle aç.

```powershell
dotnet run --project src/RepairTwin.Desktop -- --central-demo
```

API konsolundaki `http://127.0.0.1:<port>` adresini, şirket ve şube numarasını, personel kimliğini ve parolasını gir. Oturum 8 saat geçerlidir ve yalnızca seçilen şubede kullanılır. Oturum anahtarı yalnızca bellekte tutulur. **Oturumu kapat** ya da pencereyi kapatmak oturumu sunucuda da iptal eder. Parola atanmamış sentetik demo için API'yi `--demo-tokens`, masaüstünü `--central-demo --demo-token` ile açıp konsoldaki anahtarı kullanabilirsin. Mevcut bir kabulün `RT-` takip numarasıyla kaydı aç. Yetkili operatör **İncelemeye al** işlemini kullanabilir. Eski sürümde ekrandaki kayıt temizlenir ve yeniden sorgulama gerekir. İkinci masaüstü oturumunda başka bir sentetik personelle aynı veya başka şubenin yetkilerini karşılaştırabilirsin. `--central-demo` olmadan masaüstü yerel SQLite profiliyle açılır.

**Yeni kabul** ile sentetik cihaz numarasını, arıza açıklamasını ve varsa fiziksel teslim bilgilerini gir. Bağlantı kesilirse **Aynı isteği yeniden dene** seçeneği mevcut taslağı aynı anahtarla gönderir. Taslak pencere açıkken ve ilk oturuma bağlıyken bellekte tutulur. Kabulün takip numarası gösterildikten sonra detay yüklenemezse **Kaydı getir** ile sorguyu yenile.

Yanıtı belirsiz kabul penceresinde işlem referansını kopyalayabilirsin. Sonucu daha sonra görmek için aynı personel ve şubeyle **Kabul sonucunu bul** ekranını aç. Önceki kabul kaydedildiyse takip numarası ve ayrıntı gösterilir. Sorgu sonucu henüz doğrulanamıyorsa referansı ve oturum kapsamını kontrol et.

**İş kuyruğu** yetkili operatörün şubesindeki kabulleri en yeniden en eskiye listeler. **Kaydı aç** seçili kabulün ayrıntısını getirir. **Önceki** ve **Sonraki** ile sayfalar arasında geç, yeni kabulleri görmek için **Yenile** ile başa dön.

Teknisyen oturumunda **Bana atananlar** kişisel kuyruğu açar. Liste güncel iş emrindeki teknisyene göre oluşur ve işin önceliğini gösterir. Başka bir teknisyene aktarılan kayıt, liste yenilendiğinde yeni sahibinin kuyruğunda görünür.

Açık kayıtta **İş emri** ile şubenin aktif teknisyenini ve önceliğini seçip kaydet. Başka bir oturum planı değiştirdiyse **Yenile** ile güncel sürümü aç. **Atama geçmişi**, ayrı okuma izni olan personele kayıtlı sürümleri, teknisyenleri, öncelikleri, işlemi yapan kişiyi ve zamanı gösterir.

Atanmış teknisyen incelenen kaydı açıp **Onarımı tamamla** ile yapılan işlemi kaydeder. Son not ve yeni durum kaydın ayrıntısında görünür. Eski kopyadan gönderilen işlem reddedildiğinde güncel kaydı yeniden getir.

Onarımı biten kayıt için yetkili denetçi **Kalite kontrol** ekranından üç kontrolün sonucunu kaydeder. Başarısız bir adım varsa bulgu yazılır. Kayıtlı karar, onarım sürümü ve denetçi bilgisiyle yeniden okunabilir.

Son kalite kontrolü başarısızsa yetkili operatör **Kalite kontrol → Atölyeye geri al** ile kaydı aynı takip numarasıyla atölyeye gönderir. Atanan teknisyen yeni bir onarım notu kaydeder. Durum geçmişinde onarım satırı seçilerek o onarımın notu okunur. Son onarımın kalite kontrolü başarılıysa yetkili operatör **Teslim et** ekranından müşteri teslimini onaylar. Teslim de aynı geçmişe eklenir.

**Kalite kontrol → Kalite geçmişi** penceresinde onarım sürümünü seçerek o denemenin kararını, kontrol eden personeli, tarihini, bulgusunu ve test sonuçlarını inceleyebilirsin. **Daha eski** önceki sayfaya geçer.

**Depo stoku** penceresinde oturumun şubesine ait depoları seçebilirsin. Her satır fiziksel, ayrılan ve kullanılabilir adedi gösterir. Kullanılabilir adet tanımlanan ikmal eşiğine ulaştığında ikmal uyarısı görünür.

**İş emri → İş emri parçaları** ekranında depo ve parça satırını seçip **Ayır**, **Kullan** veya **Ayırmayı kaldır** işlemini yapabilirsin. Sonuç doğrulanamazsa pencere açıkken tutulan aynı işlem için **Aynı işlemi yeniden dene** düğmesini kullan.

**Kaydı kapat** penceresinden izin verilen iptal veya onarılamaz sonucunu seçip gerekçeyi kaydet. Sistemde bu işe ayrılmış parçalar serbest kalır. Kapanış gerekçesi aynı takip numarasının durum geçmişinde görülür.

**İş emri → Teklifler** ekranından parça ya da işçilik kalemlerini gir. Müşterinin kararını temas kanalıyla kaydet. **Önceki sürüm** eski tutarı ve kararı açar. Güncel teklif onaylandığında parça kullanımına ve onarım tamamlamaya geçilebilir.

PostgreSQL pilot istemcileri için aynı kapsamlı API yoluna `/idempotent` ekleyerek `POST` kullanılabilir. Bu uç nokta geçerli `Idempotency-Key` gerektirir. Başarılı kabul ve aynı içeriğin tekrarı `201` ile aynı takip numarasını ve normal sorgu yolunu döndürür. SQLite denemesinde ilk kabul yolu kullanılabilir.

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
