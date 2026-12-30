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
  <a href="#proje-özeti-ne-yapar-neden-var-nasıl-çalışır">Proje özeti</a> ·
  <a href="#özellik-özellik-ekran-görüntüleri">Tüm görüntüler</a> ·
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

## Proje özeti: ne yapar, neden var, nasıl çalışır

Bu bölüm özellikleri, kullanılan bileşenleri ve kod yapısını gerekçeleriyle bir arada anlatır.

### Özellikler ve nedenleri

| Özellik | Ne yapar | Neden var |
| --- | --- | --- |
| **Müşteri ve cihaz kaydı** | Müşteri ve cihaz bilgisi bir kez girilir, sonra listeden seçilir. | Müşteri tekrar geldiğinde bilgileri hazırdır, hangi cihazın kime ait olduğu bellidir. |
| **Kabul kaydı ve PDF fişi** | Arıza, fiziksel durum, aksesuarlar ve hasar notu yazılır, takip numarası verilir. | "Verdiğimde çizik yoktu" gibi anlaşmazlıklarda yazılı kayıt olur. |
| **Teknisyen ve iş emri** | İşe teknisyen, öncelik, hedef tarih, arıza kategorisi ve teşhis eklenir. | İşten kimin sorumlu olduğu ve hangi işin geciktiği görülür. |
| **Sürümlü teklif** | Parça ve işçilik kalem kalem yazılır. Yeni fiyat yeni sürüm açar, eskisi silinmez. | Müşteriye hangi fiyatın verildiği ve kararı kayıtta kalır. Verilen son teklif onaylanmadan onarım tamamlanamaz. |
| **Parça stoku** | Parça önce iş emrine ayrılır, kullanılınca stoktan düşer. Her hareket listelenir. | Yetersiz stokla parça ayrılamaz. İkmal eşiğine inen parça "Kritik" görünür, sipariş zamanı anlaşılır. |
| **Onarım notu** | Yapılan işlem yazılır, boş bırakılamaz. | Cihaza ne yapıldığı sonradan da bilinir. |
| **Kalite kontrol** | Arıza kategorisine göre test listesi doldurulur. | Kontrolü geçmeyen cihaz teslim edilemez, atölyeye geri alınır. |
| **Teslim ve PDF fişi** | Teslim zamanı, onarım notu ve kalite sonucu fişe yazılır. | Müşteriye yapılan işin belgesi verilir. |
| **Garanti** | Teslimden sonra garanti bitiş tarihi kaydedilir. Aynı cihazın yeni kaydı önceki onarıma bağlanabilir. | Tekrar gelen cihazın garanti kapsamında olup olmadığı anlaşılır. |
| **Yapay zekâ özeti** | Şikâyet ve onarım notu bir iki cümleyle özetlenir. | Uzun notu okumadan durum anlaşılır. Model aynı bilgisayarda çalışır, metin internete gönderilmez. |
| **Rapor, arama ve filtre** | Kayıtlar duruma göre süzülür, takip numarasıyla bulunur, tarih aralığına göre raporlanır. | Bekleyen, geciken ve tekrar eden işler tek yerden izlenir. |
| **Kaydı kapatma** | Tamamlanmayacak iş, gerekçesi yazılarak kapatılır. | Yarım kalan işin neden bittiği bilinir, ayrılmış parçalar stoğa döner. |
| **Kurulum paketi** | Uygulamayı kullanıcı klasörüne kurar, Başlat menüsüne kısayol ekler. | Geliştirme araçları olmadan kurulabilir. |
| **Çok şubeli pilot** | Parolalı giriş, roller, depo stoku ve müşteri takip bağlantısı sunar. | Şubelerin yetkileri ayrılır. Müşteri aramadan durumu görür, teklifi internetten onaylar. |

WhatsApp/SMS bildirimi ve e-Arşiv fatura henüz yoktur.

### Kullanılan DevExpress bileşenleri

Arayüz DevExpress WinForms 25.2 ile yazılmıştır. Hazır tablo, giriş kutusu ve PDF bileşenleri kullanıldığı için geliştirme iş kurallarına odaklanabilmiştir.

| Bileşen | Projede ne için kullanılıyor |
| --- | --- |
| `XtraForm` | Bütün pencerelerin temel sınıfı |
| `GridControl` ve `GridView` | İş listesi, teklif kalemleri, stok, parça hareketleri ve rapor tabloları |
| `XtraTabControl` | Ana ekrandaki "Yeni kayıt", "Kayıt detayı" ve "İş emri" sekmeleri |
| `TextEdit` | Ad, telefon, model ve seri numarası gibi tek satırlık yazılar |
| `MemoEdit` | Arıza açıklaması, teşhis ve onarım notu gibi uzun yazılar |
| `LookUpEdit` | Veritabanından gelen müşteri, cihaz ve teknisyen listesinden seçim |
| `ComboBoxEdit` | Öncelik, arıza kategorisi ve kalite testi sonucu gibi sabit seçenekler |
| `SpinEdit` | Adet, birim fiyat ve ikmal eşiği gibi sayılar |
| `DateEdit` | Hedef tarih, garanti bitişi ve rapor aralığı |
| `CheckEdit` | "Yalnız kritik stok" ve "İkmal eşiğini kullan" gibi aç/kapa seçimleri |
| `ListBoxControl` | Kaydın tarihli durum geçmişi |
| `SimpleButton` ve `LabelControl` | Düğmeler ve etiketler |
| `XtraMessageBox` | Kapanış gerekçesi uyarısı ve bazı onay soruları |
| `PrintingSystem` (XtraPrinting) | Kabul ve teslim fişlerinin PDF çıktısı |

Stok yetersizliği gibi kural uyarılarının çoğu ayrı bir kutuda değil, pencerenin içindeki mesaj satırında gösterilir.

### Katmanlar ve veritabanı

| Katman | Görevi | Neden ayrı |
| --- | --- | --- |
| `RepairTwin.Core` | Alan sınıfları ve iş kuralları | Hiçbir katmana bağlı değildir, arayüz değişse de kurallar değişmez. |
| `RepairTwin.Application` | İş akışları ve arayüzler (interface) | Akış, verinin nerede saklandığını bilmez. |
| `RepairTwin.Data` | EF Core, SQLite ve Ollama bağlantısı | Veri erişimi tek yerde toplanır. |
| `RepairTwin.Desktop` | WinForms ve DevExpress ekranları | Ekran kodu iş kurallarından ayrılır. |

- **SQLite** masaüstü sürümünde kullanılır. Tek dosyadır, ayrı sunucu kurulumu gerektirmez.
- **Entity Framework Core** C# nesnelerini tablolara eşler. Kayıt ekleme ve sorgular C# ile yazılır, SQL komutunu EF Core üretir. Tablo değişiklikleri migration dosyalarıyla izlenir.
- **PostgreSQL** çok şubeli pilotta kullanılır, çünkü birden fazla kullanıcı aynı anda merkezî veriye erişir.

Ana iş sınıfları: `Customer`, `Device`, `ServiceRequest`, `WorkOrder`, `Technician`, `ServiceQuote`, `StockPart`, `QualityCheck` ve `ServiceWarranty`.

### Nesne tabanlı programlama: nerede ve neden

| Kavram | Koddaki yeri | Neden kullanıldı |
| --- | --- | --- |
| **Kalıtım** | `IntakeForm`, `QuoteForm` ve diğer pencereler `XtraForm` sınıfından, veritabanı bağlamı `RepairTwinDbContext` EF Core `DbContext` sınıfından türer. Özel hata sınıfı `ServiceIntakeDeviceNotFoundException` de `InvalidOperationException` sınıfından gelir. | Hazır davranış yeniden yazılmadan kullanılır. |
| **Çok biçimlilik** | `SqliteServiceRequestStore`, `IServiceRequestStore` arayüzünü uygular. `ServiceIntake` yalnızca arayüzü tanır. Testlerdeki `FixedClock` da `TimeProvider` yerine geçer. | Veritabanı sınıfı iş akışı değişmeden değiştirilebilir. Testler sabit saatle çalışır. |
| **Kapsülleme** | `ServiceRequest.Status` dışarıdan atanamaz. `BeginInspection`, `CompleteRepair`, `ReopenForRepair`, `Deliver` ve `Close` metotlarıyla değişir. | Durum sırası atlanamaz, kural her yerde aynı uygulanır. |
| **Enum** | `ServiceStatus`, `QuoteStatus`, `WorkPriority` | Durumlar serbest metin yerine sabit değerlerle tutulur. |
| **Generic tipler** | `DbSet<Customer>`, `IReadOnlyList<ServiceStatusChange>` | Koleksiyona yanlış türde nesne eklenmesini derleyici engeller. |
| **Partial sınıf** | `IntakeForm`: ana dosya, `Layout`, `Receipts` ve `Closure` | Büyük ekranın kodu konularına göre bölünür. |
| **İstisna yönetimi** | `IntakeForm.RunAsync` içindeki `try/catch/finally` | Hata programı kapatmaz, Türkçe mesaj olarak görünür. |

### Örnek akış: müşteri ekleme

1. [`IntakeForm.cs`](src/RepairTwin.Desktop/IntakeForm.cs): düğmeye basılınca `AddCustomerAsync` çalışır ve müşteri penceresini açar.
2. [`CatalogDialog.cs`](src/RepairTwin.Desktop/CatalogDialog.cs): ad ve telefonu alır, ad boşsa uyarır.
3. [`IntakeWorkspace.cs`](src/RepairTwin.Data/IntakeWorkspace.cs): nesneyi oluşturur ve kaydeder.
4. [`Customer.cs`](src/RepairTwin.Core/Customer.cs): kuralı denetler. Ad zorunludur ve en fazla 100 karakterdir, telefon isteğe bağlıdır.

```csharp
var customer = new Customer(name, phone);
db.Customers.Add(customer);
await db.SaveChangesAsync(cancellationToken);
```

Ekran, kural ve kayıt ayrı sınıflarda olduğu için her biri diğerlerini bozmadan değiştirilebilir.

## Özellik özellik ekran görüntüleri

İş emri, teklif sürümleri, kalan kalite kontrolü, garanti, rapor, AI ve PDF fişi görüntüleri [Ekranlar](#ekranlar) bölümündedir. Aşağıdakiler geri kalan adımları gösterir. Bütün kayıtlar sentetiktir.

### Masaüstü uygulaması

Müşteri eklemeden teslime kadar iş sırasıyla.

<table>
  <tr>
    <td width="50%" valign="top">
      <img src="docs/images/ilk-acilis.png" alt="Boş iş listesi ve yeni kayıt formu"><br>
      <b>Yeni kayıt ekranı.</b> Müşteri ve cihaz seçilir, arıza yazılır, servis kaydı açılır.
    </td>
    <td width="50%" valign="top">
      <img src="docs/images/liste-filtre.png" alt="İş listesinde durum filtresi açık"><br>
      <b>Arama ve filtre.</b> Kayıtlar duruma göre süzülür veya takip numarasıyla bulunur.
    </td>
  </tr>
  <tr>
    <td width="50%" valign="top">
      <img src="docs/images/musteri-ekle.png" alt="Müşteri ekle penceresi: ad soyad ve telefon"><br>
      <b>Müşteri ekleme.</b> Ad zorunlu, telefon isteğe bağlıdır.
    </td>
    <td width="50%" valign="top">
      <img src="docs/images/cihaz-ekle.png" alt="Cihaz ekle penceresi: marka, model ve seri numarası"><br>
      <b>Cihaz ekleme.</b> Cihaz seçili müşteriye bağlanır.
    </td>
  </tr>
  <tr>
    <td width="50%" valign="top">
      <img src="docs/images/kabul-uyarisi.png" alt="Kabul bilgileri penceresinde kırmızı hasar notu uyarısı"><br>
      <b>Kabul uyarısı.</b> Görünür hasar seçilirse hasar notu istenir.
    </td>
    <td width="50%" valign="top">
      <img src="docs/images/teknisyen-ekle.png" alt="Teknisyen ekle penceresi: ad soyad ve uzmanlık"><br>
      <b>Teknisyen ekleme.</b> Teknisyen kaydedilir ve iş emrinde seçilir.
    </td>
  </tr>
  <tr>
    <td width="50%" valign="top">
      <img src="docs/images/teklif-kalemi.png" alt="Teklif kalemi ekle penceresi: tür, açıklama, adet, birim fiyat"><br>
      <b>Teklif kalemi.</b> Parça ve işçilik ayrı kalem olarak yazılır.
    </td>
    <td width="50%" valign="top">
      <img src="docs/images/teklif-onayi.png" alt="Müşteri kararı onay sorusu"><br>
      <b>Müşteri onayı.</b> Müşterinin kararı teklif sürümüne kaydedilir.
    </td>
  </tr>
  <tr>
    <td width="50%" valign="top">
      <img src="docs/images/yetersiz-stok.png" alt="Yetersiz stok uyarısı: kullanılabilir adet 3"><br>
      <b>Yetersiz stok.</b> Üç adet varken dört parça ayrılamaz.
    </td>
    <td width="50%" valign="top">
      <img src="docs/images/parca-hareketleri.png" alt="Stok girişi, rezervasyon ve onarımda kullanım hareketleri"><br>
      <b>Parça hareketleri.</b> Giriş, rezervasyon ve kullanım tarihiyle listelenir.
    </td>
  </tr>
  <tr>
    <td width="50%" valign="top">
      <img src="docs/images/ikmal-esigi.png" alt="İkmal eşiği penceresi: eşik 5"><br>
      <b>İkmal eşiği.</b> Kullanılabilir adet eşiğe inince stok kritik görünür.
    </td>
    <td width="50%" valign="top">
      <img src="docs/images/kaydi-kapat.png" alt="Servis kaydını kapat penceresi: kapanış türü ve gerekçe"><br>
      <b>Kaydı kapatma.</b> Tamamlanmayacak iş gerekçesiyle kapatılır.
    </td>
  </tr>
  <tr>
    <td width="50%" valign="top">
      <img src="docs/images/onarim-notu-uyarisi.png" alt="Ana ekranda Onarım notunu girin uyarısı"><br>
      <b>Onarım notu zorunlu.</b> Not boşsa onarım tamamlanamaz. Uyarı sol alttadır.
    </td>
    <td width="50%" valign="top">
      <img src="docs/images/teslim-reddi.png" alt="Ana ekranda kalite kontrolü olmadan teslim reddi"><br>
      <b>Teslim engeli.</b> Başarılı kalite kontrolü yoksa teslim reddedilir. Uyarı sol alttadır.
    </td>
  </tr>
  <tr>
    <td width="50%" valign="top">
      <img src="docs/images/kalite-basarili.png" alt="İkinci onarımda başarılı kalite kontrolü"><br>
      <b>Başarılı kalite kontrolü.</b> İkinci onarım testleri geçer, kayıt teslime hazır olur.
    </td>
    <td width="50%" valign="top">
      <img src="docs/images/teslim-onayi.png" alt="Teslimi doğrula sorusu ve durum geçmişi"><br>
      <b>Teslim onayı.</b> Teslimden önce onay istenir.
    </td>
  </tr>
</table>

### Çok şubeli merkezî pilot

Aynı akışın API ve PostgreSQL ile çalışan sürümü. Görüntülerdeki sunucu yerel bilgisayardadır.

<table>
  <tr>
    <td width="50%" valign="top">
      <img src="docs/images/merkez-giris.png" alt="Merkezî pilotta parolalı giriş ekranı"><br>
      <b>Parolalı giriş.</b> Personel kendi şubesi için oturum açar.
    </td>
    <td width="50%" valign="top">
      <img src="docs/images/merkez-ana-pencere.png" alt="Merkezî pilotta teslim edilmiş kayıt ve durum geçmişi"><br>
      <b>Merkezî servis kaydı.</b> Kayıt, durum geçmişi ve işlemler tek penceredir.
    </td>
  </tr>
  <tr>
    <td width="50%" valign="top">
      <img src="docs/images/merkez-yeni-kabul.png" alt="Merkezî pilotta yeni servis kabulü"><br>
      <b>Yeni kabul.</b> Cihaz numarası ve arızayla kayıt açılır.
    </td>
    <td width="50%" valign="top">
      <img src="docs/images/merkez-kabul-sonucu.png" alt="Merkezî pilotta işlem referansıyla kabul sorgulama"><br>
      <b>Kabul sonucunu bulma.</b> Bağlantı koptuysa kaydın oluşup oluşmadığı referansla sorgulanır.
    </td>
  </tr>
  <tr>
    <td width="50%" valign="top">
      <img src="docs/images/merkez-is-kuyrugu.png" alt="Merkezî pilotta şube servis kuyruğu"><br>
      <b>İş kuyruğu.</b> Şubenin kayıtları sayfa sayfa listelenir.
    </td>
    <td width="50%" valign="top">
      <img src="docs/images/merkez-bana-atananlar.png" alt="Merkezî pilotta teknisyene atanan işler"><br>
      <b>Bana atananlar.</b> Teknisyen kendi işlerini görür.
    </td>
  </tr>
  <tr>
    <td width="50%" valign="top">
      <img src="docs/images/merkez-is-emri.png" alt="Merkezî pilotta iş emri planı"><br>
      <b>İş emri planı.</b> Şubedeki teknisyen ve öncelik seçilir.
    </td>
    <td width="50%" valign="top">
      <img src="docs/images/merkez-atama-gecmisi.png" alt="Merkezî pilotta atama geçmişi"><br>
      <b>Atama geçmişi.</b> Atamayı kimin, ne zaman yaptığı görülür.
    </td>
  </tr>
  <tr>
    <td width="50%" valign="top">
      <img src="docs/images/merkez-teklif.png" alt="Merkezî pilotta müşteri kararı bekleyen teklif"><br>
      <b>Teklif.</b> Kalemler, toplam ve müşteri kararı kaydedilir.
    </td>
    <td width="50%" valign="top">
      <img src="docs/images/merkez-onarim.png" alt="Merkezî pilotta onarımı tamamlama penceresi"><br>
      <b>Onarımı tamamlama.</b> Yapılan onarım yazılarak kaydedilir.
    </td>
  </tr>
  <tr>
    <td width="50%" valign="top">
      <img src="docs/images/merkez-kalite-kontrol.png" alt="Merkezî pilotta kalite kontrol penceresi"><br>
      <b>Kalite kontrol.</b> Her test için sonuç seçilir.
    </td>
    <td width="50%" valign="top">
      <img src="docs/images/merkez-kalite-gecmisi.png" alt="Merkezî pilotta kalite kararları geçmişi"><br>
      <b>Kalite geçmişi.</b> Kontrol eden kişi, sonuç ve bulgular saklanır.
    </td>
  </tr>
  <tr>
    <td width="50%" valign="top">
      <img src="docs/images/merkez-teslim.png" alt="Merkezî pilotta cihaz teslimi"><br>
      <b>Teslim.</b> Kaliteden geçen cihazın teslimi kaydedilir.
    </td>
    <td width="50%" valign="top">
      <img src="docs/images/merkez-depo-stoku.png" alt="Merkezî pilotta depo stoku ve ikmal durumu"><br>
      <b>Depo stoku.</b> Şube deposundaki adetler ve ikmal ihtiyacı görülür.
    </td>
  </tr>
  <tr>
    <td width="50%" valign="top">
      <img src="docs/images/merkez-operasyon.png" alt="Merkezî pilotta şube operasyon özeti"><br>
      <b>Şube operasyonu.</b> İşlerin durumlara göre sayısı görülür.
    </td>
    <td width="50%" valign="top">
      <img src="docs/images/merkez-cihaz-musteri.png" alt="Merkezî pilotta cihaz ve müşteri geçmişi"><br>
      <b>Cihaz ve müşteri geçmişi.</b> Cihazın sahibi ve önceki servisleri görülür.
    </td>
  </tr>
  <tr>
    <td width="50%" valign="top">
      <img src="docs/images/merkez-personel.png" alt="Merkezî pilotta şube personeli ve roller"><br>
      <b>Personel ve roller.</b> Yönetici personel ekler, rol verir veya pasifleştirir.
    </td>
    <td width="50%" valign="top">
      <img src="docs/images/merkez-parola.png" alt="Merkezî pilotta eşleşmeyen yeni parola uyarısı"><br>
      <b>Parola değiştirme.</b> Yeni parola en az 12 karakterdir ve iki kez yazılır.
    </td>
  </tr>
</table>

### Müşteri takip sayfası

Müşteri, servisin verdiği bağlantıyı tarayıcıda açar.

<table>
  <tr>
    <td width="50%" valign="top">
      <img src="docs/images/merkez-takip-baglantisi.png" alt="Takip bağlantısı oluşturma penceresi"><br>
      <b>Bağlantı oluşturma.</b> Personel bağlantıyı oluşturur, kopyalar veya iptal eder.
    </td>
    <td width="50%" valign="top">
      <img src="docs/images/takip-sayfasi.png" alt="Müşteri sayfası: durum, teklif, onay ve ret düğmeleri"><br>
      <b>Durum ve teklif.</b> Müşteri durumu görür, teklifi onaylar veya reddeder.
    </td>
  </tr>
  <tr>
    <td width="50%" valign="top">
      <img src="docs/images/takip-onay.png" alt="Müşteri sayfasında onaylanmış teklif"><br>
      <b>Onay sonucu.</b> Kararın tarihi sayfada görünür.
    </td>
  </tr>
</table>

### Kurulum

Windows kurulumu ve oluşan kısayollar.

<table>
  <tr>
    <td width="50%" valign="top">
      <img src="docs/images/kurulum.png" alt="Kurulum programı dosyaları ayıklıyor"><br>
      <b>Kurulum.</b> Dosyalar ayıklanır ve uygulama kullanıcı klasörüne kurulur.
    </td>
    <td width="50%" valign="top">
      <img src="docs/images/kisayollar.png" alt="RepairTwin ve RepairTwin merkezî pilot kısayolları"><br>
      <b>Kısayollar.</b> Masaüstü uygulaması ve merkezî pilot ayrı açılır.
    </td>
  </tr>
</table>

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
