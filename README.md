<p align="center">
  <img src="docs/images/banner.png" alt="RepairTwin AI: teknik servis için cihaz kabulünden teslime kadar izlenebilir onarım yönetimi" width="100%">
</p>

<p align="center">
  <img alt=".NET 10" src="https://img.shields.io/badge/.NET-10-512BD4?logo=dotnet&logoColor=white">
  <img alt="C#" src="https://img.shields.io/badge/C%23-Windows%20Forms-00594F">
  <img alt="DevExpress 25.2" src="https://img.shields.io/badge/DevExpress-25.2-FF7200">
  <img alt="SQLite ve EF Core 10" src="https://img.shields.io/badge/SQLite-EF%20Core%2010-003B57?logo=sqlite&logoColor=white">
  <img alt="Ollama gemma3:4b" src="https://img.shields.io/badge/Yerel%20AI-Ollama%20gemma3%3A4b-333333?logo=ollama&logoColor=white">
</p>

<p align="center">
  <a href="#ekranlar">Ekranlar</a> ·
  <a href="#özellikler">Özellikler</a> ·
  <a href="#kurulum-ve-çalıştırma">Kurulum</a> ·
  <a href="#mimari">Mimari</a> ·
  <a href="#testler">Testler</a> ·
  <a href="#belgeler">Belgeler</a> ·
  <a href="docs/teslim/RepairTwin_AI_Proje_Raporu.pdf">Proje raporu</a>
</p>

RepairTwin AI, bir teknik servisin günlük işini tek uygulamada toplayan C# masaüstü yazılımıdır. Cihazın hangi aşamada olduğu, müşteriye hangi fiyatın verildiği, hangi parçanın kullanıldığı ve kalite kontrolden geçip geçmediği aynı takip numarası altında kayıtlıdır.

Uygulama kayıt tutmanın yanında iş kurallarını da uygular. Onaylanmamış teklifle onarım tamamlanamaz, stokta olmayan parça ayrılamaz, kalite kontrolünü geçmeyen cihaz teslim edilemez.

Proje, Nesne Tabanlı Programlama dersinin dönem projesi olarak geliştirildi. Çok şubeli kullanım için ayrı bir API ve PostgreSQL pilotu da içerir.

**Proje raporu:** [PDF olarak aç](docs/teslim/RepairTwin_AI_Proje_Raporu.pdf) · [Word dosyası (.docx)](docs/teslim/RepairTwin_AI_Proje_Raporu.docx)

## Ekranlar

Görüntüler çalışan uygulamadan, sentetik verilerle alınmıştır.

![Ana ekran: solda servis iş listesi ve sayaçlar, sağda seçili kaydın durum geçmişi](docs/images/ana-ekran.png)

**Atölye yönetimi.** Açık, geciken ve teslim edilen işler solda, seçili kaydın ayrıntısı ve tarihli durum geçmişi sağda görünür.

<table>
  <tr>
    <td width="50%" valign="top">
      <img src="docs/images/teklif.png" alt="Teklif ekranı: iki sürüm, parça ve işçilik kalemleri, toplam tutar"><br>
      <b>Sürümlü teklif.</b> Parça ve işçilik kalemlerinden toplam hesaplanır. Reddedilen sürüm değişmeden saklanır, yeni fiyat yeni sürümle verilir.
    </td>
    <td width="50%" valign="top">
      <img src="docs/images/parca-stoku.png" alt="İş emri parçaları: fiziksel, ayrılmış ve kullanılabilir stok ile hareket geçmişi"><br>
      <b>Parça ve stok.</b> Fiziksel, ayrılmış ve kullanılabilir adet ayrı izlenir. Her giriş, rezervasyon ve kullanım hareket olarak yazılır.
    </td>
  </tr>
  <tr>
    <td width="50%" valign="top">
      <img src="docs/images/kalite-kontrol.png" alt="Kalite kontrol ekranı: başarısız görüntü kararlılığı testi ve atölyeye geri al düğmesi"><br>
      <b>Kalite kontrol.</b> Kontrol listesi arıza kategorisine göre oluşur. Bir adım kalırsa cihaz teslim edilmez, atölyeye geri alınır.
    </td>
    <td width="50%" valign="top">
      <img src="docs/images/garanti.png" alt="Cihaz geçmişi ve garanti ekranı: önceki onarıma garanti kapsamında bağlanan kayıt"><br>
      <b>Garanti ve cihaz geçmişi.</b> Aynı cihaz geri geldiğinde yeni kayıt, garanti süresindeki önceki onarıma gerekçesiyle bağlanır.
    </td>
  </tr>
  <tr>
    <td width="50%" valign="top">
      <img src="docs/images/atolye-raporu.png" alt="Atölye raporu: model ve arıza kategorisine göre kabul ve tekrar sayıları"><br>
      <b>Atölye raporu.</b> Kabuller model ve arıza kategorisine göre gruplanır. Tekrar eden arızalar önceki onarım numarasıyla listelenir.
    </td>
    <td width="50%" valign="top">
      <img src="docs/images/ai-tekrar.png" alt="Yerel AI incelemesi: iki kaynak kaydı karşılaştıran metin"><br>
      <b>AI ile tekrar incelemesi.</b> Yerel model iki kaydın teknik notlarını karşılaştırır, kaynak takip numaralarını gösterir ve kontrol önerir.
    </td>
  </tr>
</table>

<details>
<summary><b>Diğer ekranlar ve PDF fişleri</b></summary>
<br>
<table>
  <tr>
    <td width="50%" valign="top">
      <img src="docs/images/is-emri.png" alt="İş emri: teknisyen, öncelik, hedef tarih, arıza kategorisi ve teşhis notu"><br>
      <b>İş emri.</b> Teknisyen, öncelik, hedef tarih, arıza kategorisi ve teşhis notu.
    </td>
    <td width="50%" valign="top">
      <img src="docs/images/kabul-bilgileri.png" alt="Kabul bilgileri: fiziksel durum, aksesuar ve hasar notu"><br>
      <b>Kabul bilgileri.</b> Cihazın fiziksel durumu, aksesuarları ve hasar notu.
      <br><br>
      <img src="docs/images/ai-ozeti.png" alt="AI özeti: arıza ve onarım notundan üretilen kısa özet"><br>
      <b>AI özeti.</b> Şikâyet ve onarım notundan kısa servis özeti.
    </td>
  </tr>
  <tr>
    <td width="50%" valign="top">
      <img src="docs/images/kabul-fisi.png" alt="PDF servis kabul fişi"><br>
      <b>Kabul fişi (PDF)</b>
    </td>
    <td width="50%" valign="top">
      <img src="docs/images/teslim-fisi.png" alt="PDF servis teslim fişi"><br>
      <b>Teslim fişi (PDF)</b>
    </td>
  </tr>
</table>
</details>

## Özellikler

| Alan | Uygulamanın yaptığı |
| --- | --- |
| **Müşteri ve cihaz** | Cihaz ekleme, listeleme, düzenleme ve silme. Servis geçmişi olan cihaz silinemez. |
| **Servis kabulü** | `RT-000001` biçiminde takip numarası, arıza açıklaması, fiziksel durum, aksesuarlar ve PDF kabul fişi. |
| **İş emri** | Teknisyen ataması, öncelik, hedef tarih, arıza kategorisi ve teşhis. Hedefi geçen işler ayrı sayılır. |
| **Teklif** | Sürümlü teklif, müşteri onayı veya reddi. Son teklif onaylı değilse onarım tamamlanamaz. |
| **Parça stoku** | Stok girişi, rezervasyon, kullanım, iade ve ikmal eşiği. Açık rezervasyon varken onarım kapanmaz. |
| **Kalite ve teslim** | Kategoriye göre kontrol listesi, yeniden onarım döngüsü, kalite şartlı teslim ve PDF teslim fişi. |
| **Garanti ve rapor** | Garanti bitişi, önceki onarıma bağlantı, tekrar eden arıza ve ortalama teslim süresi. |
| **Yerel yapay zekâ** | Servis özeti ve tekrar incelemesi. Model aynı bilgisayarda çalışır, müşteri kartı isteğe eklenmez. |

### Bir kaydın yaşam döngüsü

```mermaid
stateDiagram-v2
    direction LR
    state "Alındı" as Alindi
    state "İnceleniyor" as Inceleniyor
    state "Onarım tamamlandı" as Tamam
    state "Yeniden onarım" as Yeniden
    state "Teslim edildi" as Teslim
    [*] --> Alindi
    Alindi --> Inceleniyor
    Inceleniyor --> Tamam: onarım notu
    Tamam --> Teslim: kalite geçti
    Tamam --> Yeniden: kalite kaldı
    Yeniden --> Tamam: yeni onarım notu
    Teslim --> [*]
```

Onarımı tamamlanmamış kayıt gerekçeyle **İptal edildi**, incelemesi başlamış kayıt ayrıca **Onarılamaz** olarak kapatılabilir. Durum değişiklikleri yalnızca `ServiceRequest` sınıfının metotlarından geçer ve tarihiyle geçmişe yazılır.

## Kurulum ve çalıştırma

**Gerekenler**

- Windows ve [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)
- DevExpress WinForms 25.2 lisansı veya deneme anahtarı ([kurulum](https://docs.devexpress.com/GeneralInformation/405494/trial-register/set-up-your-dev-express-license-key?v=25.2)). Paketler NuGet’ten gelir, anahtar makinede kalır ve depoya eklenmez.
- İsteğe bağlı: Visual Studio 2026 (.NET masaüstü geliştirme iş yükü)
- İsteğe bağlı: AI özellikleri için [Ollama](https://docs.ollama.com/windows)

```powershell
git clone https://github.com/dildasoftware/RepairTwin.git
cd RepairTwin
dotnet restore RepairTwin.slnx
dotnet build RepairTwin.slnx --no-restore
dotnet run --project src/RepairTwin.Desktop --no-build
```

AI özelliklerini kullanmak için modeli bir kez indir:

```powershell
ollama pull gemma3:4b
```

Uygulama ilk açılışta veritabanını `%LocalAppData%\RepairTwin\repairtwin.sqlite` yolunda oluşturur. Başka bir dosya kullanmak için `REPAIRTWIN_DB_PATH` ortam değişkenine yol ver. Ollama çalışmasa da servis kayıtları kullanılabilir.

**Windows kurulum paketi.** `packaging/windows/Build-Package.ps1` uygulamayı tek klasörlük bir pakete dönüştürür; `Install.ps1` yönetici izni istemeden kullanıcı klasörüne kurar ve Başlat menüsüne kısayol ekler. Yerel veriler yeniden kurulumda korunur. Ayrıntılar [`KURULUM.txt`](packaging/windows/KURULUM.txt) dosyasındadır. DevExpress deneme sürümüyle üretilen paket dağıtılamaz; yalnız kendi bilgisayarınızda kullanın.

**İlk kayıt.** Müşteri ve cihaz ekle, arızayı yaz ve **Servis kaydı aç** düğmesine bas. Sonraki adımlar [kullanım kılavuzunda](docs/KULLANIM.md) anlatılır.

## Mimari

İş kuralları arayüzden ve veritabanından ayrıdır. Oklar proje bağımlılıklarını gösterir.

```mermaid
flowchart TD
    Desktop["<b>Desktop</b><br>WinForms ve DevExpress ekranları"]
    Client["<b>ApiClient</b><br>Merkezî pilot istemcisi"]
    Api["<b>Api</b><br>ASP.NET Core, çok şubeli pilot"]
    App["<b>Application</b><br>İş akışları ve arayüzler"]
    Data["<b>Data</b><br>EF Core, SQLite, Ollama istemcisi"]
    Core["<b>Core</b><br>Alan sınıfları ve iş kuralları"]
    PG[("PostgreSQL")]
    SQ[("SQLite")]
    Desktop --> Client
    Desktop --> App
    Desktop --> Data
    Client -. HTTP .-> Api
    Client --> App
    Api --> App
    Api --> Data
    Data --> App
    App --> Core
    Data --- SQ
    Api --- PG
```

| Nesne tabanlı kavram | Koddaki örneği |
| --- | --- |
| Kapsülleme | [`ServiceRequest`](src/RepairTwin.Core/ServiceRequest.cs): durum dışarıdan atanamaz, yalnızca kuralı denetleyen metotlarla değişir. |
| Arayüz ve çok biçimlilik | [`IServiceRequestStore`](src/RepairTwin.Application/IServiceRequestStore.cs): iş akışı veritabanını bilmeden çalışır. |
| Kalıtım | Ekranlar DevExpress `XtraForm` sınıfından, veritabanı bağlamı EF Core `DbContext` sınıfından türer. |
| Koleksiyon ve generic tipler | Durum geçmişi dışarıya `IReadOnlyList<ServiceStatusChange>` olarak salt okunur verilir. |
| İstisna yönetimi | Geçersiz işlem iş kuralında reddedilir, ekranda Türkçe mesaj olarak gösterilir. |

Veri modeli ve servis kuralları [tasarım belgesinde](docs/DESIGN.md#veri-modeli) ayrıntılıdır.

### Çok şubeli merkezî pilot

Aynı servis akışı, birden fazla şube için ASP.NET Core API ve PostgreSQL üzerinde de çalışır. Pilotta şunlar bulunur:

- Şube ve rol bazlı yetki, şube yöneticisinin personel ve rol yönetimi.
- Parolalı ve 8 saatlik oturum, kendi parolasını değiştirme, hatalı girişte hesap kilitleme, giriş denetim kaydı ve istek sınırı.
- Denetim kaydı, çift gönderim koruması (`Idempotency-Key`) ve sürüm kontrolü (`ETag`).
- Ağ üzerinden kullanım için TLS (PFX sertifikasıyla; yerel bilgisayar dışında sertifika zorunludur).
- Müşteri takip bağlantısı: müşteri durumu ve tarihleri görür, karar bekleyen güncel teklifi bağlantıdan onaylar veya reddeder.

Pilot sentetik verilerle denenmiştir; canlı sunucuda çalıştırılmamaktadır. Kurulum ve HTTP örnekleri [pilot belgesindedir](docs/MERKEZI_PILOT.md).

## Testler

```powershell
dotnet test RepairTwin.slnx
```

Testler xUnit ile yazılmıştır ve gerçek, geçici veritabanları üzerinde sentetik verilerle çalışır. PostgreSQL bağlantısı verilmezse PostgreSQL testleri atlanır.

| Profil | Sonuç |
| --- | --- |
| PostgreSQL 18.7 ile, Windows, 25 Aralık 2026 | 194 test geçti |
| PostgreSQL 16 ile, Linux, 25 Aralık 2026 | 194 test geçti |
| Varsayılan profil, Linux, 25 Aralık 2026 | 128 test geçti, 66 PostgreSQL testi atlandı |

Tam profilin komutu [pilot belgesinde](docs/MERKEZI_PILOT.md#kalıcı-sentetik-postgresql-profili), doğrulama geçmişi [STATUS.md](STATUS.md) içindedir.

## Depo yapısı

```text
src/
  RepairTwin.Core          Alan sınıfları ve iş kuralları
  RepairTwin.Application   İş akışları ve arayüzler
  RepairTwin.Data          EF Core, SQLite, migration'lar, Ollama istemcisi
  RepairTwin.Desktop       WinForms ve DevExpress arayüzü
  RepairTwin.Api           Çok şubeli pilot API'si ve PostgreSQL şeması
  RepairTwin.ApiClient     Masaüstünün pilot API istemcisi
packaging/windows/         Windows kurulum paketi betikleri
tests/
  RepairTwin.Tests         Birim ve entegrasyon testleri
docs/                      Tasarım, kullanım, güvenlik ve teslim belgeleri
```

## Belgeler

| Belge | İçerik |
| --- | --- |
| Proje raporu: [PDF](docs/teslim/RepairTwin_AI_Proje_Raporu.pdf) · [Word](docs/teslim/RepairTwin_AI_Proje_Raporu.docx) | Dönem projesi raporu: plan, UML ve ER diyagramları, ekranlar, testler, kurulum ve sonuç |
| [Kullanım kılavuzu](docs/KULLANIM.md) | Masaüstü uygulamasının ekran ekran kullanımı |
| [API ve merkezî pilot](docs/MERKEZI_PILOT.md) | API kurulumu, HTTP örnekleri, PostgreSQL ve yedekleme provaları |
| [Tasarım](docs/DESIGN.md) | Veri modeli, sınıf ilişkileri ve servis kuralları |
| [Kimlik doğrulama kararı](docs/security/ADR-001-authentication.md) | Parola, oturum ve hesap kilitleme tasarımı |
| [Föy eşlemesi](docs/TRACEABILITY.md) | Dönem projesi maddeleri ve karşılık gelen kanıtlar |
| [Canlı demo](docs/teslim/CANLI_DEMO.md) | Kurulum provası ve gösterim sırası |
| [Yol haritası](ROADMAP.md) | Geliştirme aşamaları ve kabul ölçütleri |
| [Güncel durum](STATUS.md) | Son doğrulamalar ve sıradaki işler |
| [Proje bağlamı](PROJECT_CONTEXT.md) · [Çalışma kuralları](AGENTS.md) | Ürün kapsamı ve depoya katkı kuralları |
