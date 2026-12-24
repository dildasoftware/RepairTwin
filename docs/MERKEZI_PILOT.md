# Sentetik API ve merkezî pilot

Çok şubeli ASP.NET Core API’sinin ve merkezî masaüstü pilotunun kurulumu, HTTP örnekleri ve prova komutları. Yalnızca yerel ve sentetik verilerle kullanılır. Projenin tanıtımı [README](../README.md) içindedir.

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

İsteğe bağlı `condition` alanı `appearance`, `accessories` ve `note` içerir. `appearance` için `NotInspected`, `NoVisibleDamage`, `VisibleWear` ve `VisibleDamage` değerleri kullanılır. `VisibleDamage` için not zorunludur. [Yerel HTTP testleri](../tests/RepairTwin.Tests/ServiceIntakeApiTests.cs)

### Kalıcı sentetik PostgreSQL profili

Yerel PostgreSQL’de `repairtwin_e1_demo` gibi `repairtwin_e1_` önekli boş bir veritabanı oluştur. PowerShell 7’de o veritabanının bağlantı dizesini gir ve API’yi başlat. API ilk açılışta `repairtwin_e1` şemasını, iki şubeyi ve sentetik üyelikleri oluşturur. Yukarıdaki HTTP komutları aynı şekilde çalışır. API yeniden başlatıldığında kayıtlar ve üyelikler korunur. Personel oturum anahtarları yeniden üretilir.

**Parolayla giriş (ADR-001).** PostgreSQL profilinde personel kalıcı parolayla giriş yapar. Parolayı bağlantı dizesi tanımlıyken atayın; komut parolayı maskeli ve iki kez sorar, ekrana ya da komut geçmişine yazmaz. Parola değişince personelin açık oturumları kapanır. [Karar belgesi](security/ADR-001-authentication.md)

```powershell
dotnet run --project src/RepairTwin.Api -- set-password e1-staff-1-1
```

```powershell
$env:REPAIRTWIN_E1_POSTGRES = Read-Host -MaskInput 'Yerel sentetik veritabanı bağlantı dizesi'
dotnet run --project src/RepairTwin.Api
Remove-Item Env:REPAIRTWIN_E1_POSTGRES
```

#### Ağdaki ikinci bilgisayardan HTTPS ile bağlanma

API varsayılan olarak yalnız bu bilgisayarda (`http://127.0.0.1`) açılır. Ağa açmak için PFX biçiminde bir TLS sertifikası gerekir; sertifikasız ağ dinleyicisi başlatılmaz. Sertifikadaki ad, istemcinin gireceği sunucu adıyla aynı olmalıdır.

```powershell
$env:REPAIRTWIN_API_LISTEN = '0.0.0.0:8443'
$env:REPAIRTWIN_API_CERT = 'C:\RepairTwin\sertifika\servis.pfx'
$env:REPAIRTWIN_API_CERT_PASSWORD = Read-Host -MaskInput 'Sertifika parolası'
dotnet run --project src/RepairTwin.Api
Remove-Item Env:REPAIRTWIN_API_CERT_PASSWORD
```

Masaüstünde API adresi olarak `https://sunucu-adı:8443` girilir. Kendinden imzalı pilot sertifikası istemci bilgisayarda "Güvenilen Kök Sertifika Yetkilileri" deposuna eklenmeden bağlantı kurulmaz; uygulamada doğrulamayı atlayan bir seçenek yoktur. Sertifika ve parolası depoya eklenmez.

PostgreSQL profili her yeni kabulü ve denetim kaydını birlikte kaydeder. Şube 1’de önce `e1-staff-1-1` anahtarıyla kabulü oluştur. Sonra aynı şubedeki `e1-auditor-1-1` anahtarıyla denetim kaydını sorgula. Kabul personeli için `intake.create`, denetim personeli için `intake.audit.read` izni gerekir. Rol veya şube yetkisi eksikse ilgili istek `403 Forbidden` döndürür. Önceki şema sürümündeki kabuller korunur. Denetim kaydı, ikinci şema sürümünden itibaren yapılan kabuller için oluşur.

```powershell
$auditHeaders = @{ Authorization = 'Bearer <e1-auditor-1-1 anahtarı>' }
Invoke-RestMethod "$base$path/$($created.trackingNumber)/audit" -Headers $auditHeaders
```

PostgreSQL profilinde güvenli tekrar için kabul isteğine `Idempotency-Key` başlığını ekle. Anahtar aynı şirket, şube ve personel kapsamında değerlendirilir. Aynı anahtar ve aynı kabul alanları, eşzamanlı gelse de aynı takip numarasını ve `201 Created` yanıtını verir. Aynı anahtarla farklı bir kabul verisi `409 Conflict` döndürür. Anahtar 1–128 ASCII harf, rakam, `.`, `_`, `:` veya `-` içerebilir. Anahtarsız istekler mevcut kabul davranışını kullanır. [Tekrar testleri](../tests/RepairTwin.Tests/PostgreSqlIntakeIdempotencyTests.cs)

```powershell
$headers['Idempotency-Key'] = [guid]::NewGuid().ToString('N')
$created = Invoke-RestMethod "$base$path" -Method Post -Headers $headers -ContentType 'application/json; charset=utf-8' -Body $body
```

PostgreSQL profilinde `intake.inspect` izni olan personel, kabulü incelemeye almak için takip adresini önce `GET` ile okur. Dönen güçlü `ETag` değeri aynı adresteki `PATCH` isteğinin `If-Match` başlığına eklenir. Başarılı istek `204` ve yeni `ETag` döndürür. Eski etiket `412`, eksik başlık `428`, geçerli etiketle tekrarlanan geçersiz durum geçişi `409` döndürür. [İnceleme testleri](../tests/RepairTwin.Tests/PostgreSqlInspectionVersionTests.cs)

```powershell
$intakeUrl = "$base$path/$($created.trackingNumber)"
$current = Invoke-WebRequest $intakeUrl -Headers $headers
$inspectionHeaders = @{ Authorization = $headers.Authorization; 'If-Match' = [string]$current.Headers.ETag }
Invoke-WebRequest $intakeUrl -Method Patch -Headers $inspectionHeaders -ContentType 'application/json' -Body '{"status":"UnderInspection"}'
```

PostgreSQL testleri için ayrı, yerel bir sentetik kümenin `postgres` veritabanına bağlan. Test kullanıcısına veritabanı oluşturma yetkisi ver. Her test kendi `repairtwin_e1_` önekli veritabanını oluşturup kaldırır. Bağlantı değişkeni verilmediğinde PostgreSQL testleri atlanır ve varsayılan çözüm testleri çalışır. [Şema](../src/RepairTwin.Api/PostgreSql/001_branch_intake.sql) · [Denetim testleri](../tests/RepairTwin.Tests/PostgreSqlAcceptanceAuditTests.cs)

```powershell
$env:REPAIRTWIN_E1_POSTGRES_TEST = Read-Host -MaskInput 'Yerel sentetik kümenin postgres bağlantısı'
dotnet test RepairTwin.slnx -c Release
Remove-Item Env:REPAIRTWIN_E1_POSTGRES_TEST
```

### E1 sentetik SQLite aktarım provası

Yerel sentetik PostgreSQL bağlantısı `REPAIRTWIN_E1_POSTGRES_TEST` ile verildiğinde aşağıdaki testler kendi SQLite kaynak dosyasını ve boş PostgreSQL hedefini oluşturur. Kaynak salt okunur açılır. Cihaz eşlemesi, kayıt kimliği, şube, kabul zamanı ve fiziksel kabul alanları karşılaştırılır. Testler başarılı aktarımı, commit öncesi geri almayı ve ikinci cihaz eşlemesi geçersiz olduğunda toplu geri almayı kapsar. [Prova testleri](../tests/RepairTwin.Tests/PostgreSqlIntakeTransferTests.cs)

```powershell
dotnet test RepairTwin.slnx -c Release --filter FullyQualifiedName~PostgreSqlIntakeTransferTests
```

### E1 PostgreSQL yedekten geri yükleme provası

Yerel sentetik PostgreSQL bağlantısını `REPAIRTWIN_E1_POSTGRES_TEST` ile ayarla. `REPAIRTWIN_E1_POSTGRES_TOOLS` değişkenine `pg_dump` ve `pg_restore` araçlarının bulunduğu klasörü ver. Test, iki ayrı veritabanı oluşturur. Özel biçimde aldığı uygulama şeması yedeğini boş hedefe tek işlemde geri yükler ve uygulama verilerini hedef API başlamadan önce karşılaştırır. [Geri yükleme testi](../tests/RepairTwin.Tests/PostgreSqlBackupRestoreTests.cs) · [pg_restore seçenekleri](https://www.postgresql.org/docs/18/app-pgrestore.html)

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

#### Müşteri takip bağlantısı (yalnız PostgreSQL profili)

Personel `POST /api/companies/{şirket}/branches/{şube}/service-requests/{takipNo}/tracking-links` ile bağlantı açar. Yanıttaki `path` değeri (`/t/...`) yalnız bu anda gösterilir; sunucu adresiyle birleştirilip müşteriye verilir ve 30 gün geçerlidir. Aynı yola `DELETE` gönderildiğinde kaydın bütün geçerli bağlantıları iptal edilir. Masaüstünde kaydı yükledikten sonra **Takip bağlantısı** düğmesi aynı işi yapar: bağlantıyı oluşturur, panoya kopyalar ve gerektiğinde bütün bağlantıları iptal eder. Müşteri bağlantıyı tarayıcıda açtığında sade bir Türkçe sayfada yalnız takip numarasını, durumu ve tarihleri görür. Kayıtta karar bekleyen güncel bir teklif varsa sayfada kalemler ve toplam görünür; müşteri teklifi buradan onaylar veya reddeder. Karar, masaüstündeki teklif penceresinde "Müşteri, takip bağlantısı" kanalıyla görünür. Bağlantıyı internete açmadan önce HTTPS kurulumu zorunludur.

#### Personel, roller ve parola (yalnız PostgreSQL profili)

Şube yöneticisi (`branch_manager` rolü) masaüstünde **Personel** düğmesiyle şubesinin personelini görür, yeni personel ekler, rolleri değiştirir, pasifleştirir ve parola sıfırlar. Sentetik yöneticiler `e3-manager-1-1` (şube 1) ve `e3-manager-1-2` (şube 2); ilk parola `set-password` ile atanır. Her personel **Parolamı değiştir** ile kendi parolasını değiştirebilir; diğer cihazlardaki oturumları kapanır.

