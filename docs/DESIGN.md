# RepairTwin AI — Mevcut tasarım ve kurumsal dönüşüm

Kurumsal dönüşümün [denetimi ve toplu kararları](#kurumsal-dönüşüm) bu belgede yer alır. Akademik sürümün çalışan modeli aşağıdaki bölümlerdedir. Yeni ürünün 29 gereksinimi [izleme matrisinde](TRACEABILITY.md#kurumsal-gereksinim-matrisi), uygulama sırası [kurumsal yol haritasında](../ROADMAP.md#kurumsal-yol-haritası) kayıtlıdır.

## Hedef ve teslim sınırı

Teknik servis personeli bir cihazı teslim alır, şikâyeti kaydeder, takip numarasıyla kaydı bulur ve onarımın hangi aşamada olduğunu görür. Akademik sürüm tek bilgisayarda, tek servis personeliyle ve sentetik verilerle gösterilecek. Daha geniş ürün kapsamı [yol haritasında](../ROADMAP.md), dersin bağlayıcı maddeleri [föy eşlemesinde](TRACEABILITY.md) izlenir.

Akademik senaryo müşteri ve cihaz kaydı, servis kabulü, teknisyen atama, iş emri, teklif, parça stoku, onarım, kalite kontrol ve teslimi içerir. Cihaz ekranı ilişkili tabloda tam CRUD, servis detayı yerel AI özeti gösterir. Çok istasyonlu çalışma ve ürün analitiği yol haritasında ele alınır.

## Mimari ve teknoloji kararları

| Bölüm | Sorumluluk |
| --- | --- |
| `RepairTwin.Core` | Müşteri, cihaz ve servis kaydı modelleri. Servis kaydının oluşturma, takip numarası ve durum kuralları. |
| `RepairTwin.Application` | Servis kabulü, arama, inceleme, onarım ve teslim akışları. Kalıcılık arayüzü ve zaman sağlayıcısı üzerinden çalışır. |
| `RepairTwin.Data` | EF Core, SQLite, ilişkiler ve migration. Kalıcılık ve eşzamanlı güncelleme hataları. |
| `RepairTwin.Desktop` | C# Windows Forms ve DevExpress ile servis kabulü. Formlar girdi ve hata mesajlarını yönetir, işlemleri uygulama sınıflarına devreder. |
| `RepairTwin.Tests` | İş kuralı ve gerçek SQLite dosyasına karşı entegrasyon testleri. Geçici ve sentetik veriler. |

Uygulama `.NET 10`, `EF Core SQLite 10.0.12` ve `DevExpress WinForms Grid 25.2.12` kullanır. SQLite yerel demoda ayrı veritabanı sunucusu kurma ihtiyacını kaldırır. EF Core ilişki modelini ve sürümlü şemayı kodla birlikte taşır. Paket geri yükleme ve ekran çalıştırma doğrulandı. Teslim ortamındaki Visual Studio 2026, Designer ve lisans doğrulamaları [STATUS.md](../STATUS.md) içinde izlenir. [SQLite sağlayıcısı](https://learn.microsoft.com/ef/core/providers/sqlite/) · [DevExpress uyumluluğu](https://docs.devexpress.com/WindowsForms/8092/prerequisites)

## Veri modeli

```mermaid
erDiagram
    Customer ||--o{ Device : "cihaz sahibi"
    Device ||--o{ ServiceRequest : "servis kaydı"
    ServiceRequest ||--o| IntakeCondition : "kabul durumu"
    ServiceRequest ||--|{ ServiceStatusChange : "durum geçmişi"
    ServiceRequest ||--o| WorkOrder : "iş emri"
    Technician ||--o{ WorkOrder : "sorumlu"
    WorkOrder ||--o{ ServiceQuote : "teklif sürümleri"
    ServiceQuote ||--|{ QuoteLine : "kalemler"
    WorkOrder ||--o{ PartAllocation : "ayrılan ve kullanılan"
    StockPart ||--o{ PartAllocation : "iş bazında miktar"
    StockPart ||--o{ PartStockMovement : "stok hareketleri"
    WorkOrder |o--o{ PartStockMovement : "hareketin iş emri"
    ServiceRequest ||--o{ QualityCheck : "kontrol geçmişi"
    ServiceStatusChange |o--o{ QualityCheck : "onarım denemesi"
    QualityCheck ||--o{ QualityCheckItem : "adım sonuçları"
    ServiceRequest ||--o| ServiceWarranty : "teslim edilen onarımın kapsamı"
    ServiceRequest ||--o| WarrantyReturn : "garanti bağlantısı"
    ServiceWarranty ||--o{ WarrantyReturn : "önceki onarım"
```

| Kayıt | İlk alanlar ve kurallar |
| --- | --- |
| Müşteri | Ad zorunlu, telefon isteğe bağlı. |
| Cihaz | Müşteri ve marka/model alanı zorunlu. Seri numarası isteğe bağlı. Sistem cihazı veritabanı kimliğiyle ayırır. |
| Servis kaydı | Mevcut bir cihaza bağlanır. Arıza açıklaması zorunlu. Kabul zamanı, takip numarası ve güncel durum gösterilir. |
| Kabul durumu | Fiziksel durum, görünür hasar notu ve teslim alınan aksesuarlar servis kaydıyla birlikte saklanır. Aynı cihazın her kabulü ayrı bilgi taşır. |
| Durum geçmişi | Durum ve UTC zamanı saklanır. Her onarım tamamlama adımı, yapılan işin notunu da saklar. |
| Teknisyen | Ad zorunlu, uzmanlık isteğe bağlı. |
| İş emri | Tek servis kaydına bağlanır. Sorumlu teknisyen, öncelik, isteğe bağlı hedef tarih, arıza kategorisi ve teşhis notu tutulur. Sürüm numarası eski bir ekranın yeni bilgileri ezmesini engeller. |
| Teklif | İş emrine bağlı sürüm, oluşturma zamanı, müşteri kararı, karar zamanı ve isteğe bağlı karar notu tutulur. Sürüm numarası iş emri içinde benzersizdir. |
| Teklif kalemi | Parça veya işçilik, açıklama, adet ve kuruş cinsinden birim fiyat. Teklif toplamı kaydedilen kalemlerden hesaplanır. |
| Stok parçası ve tahsis | Parça kodu benzersizdir. Fiziksel miktardan ayrılan adet çıkarılarak kullanılabilir stok bulunur. İş emri ile parça çiftinde tek tahsis saklanır. |
| Stok hareketi | İşlem türü, adet, UTC zamanı, parça ve varsa iş emri saklanır. Fiziksel stok ve tahsis, hareketle aynı SQLite işleminde yazılır. |
| Kalite kontrol | Onarım tamamlama adımına bağlı sonuç, UTC zamanı ve bulgu. Başarısız kontrolde bulgu zorunludur. |
| Kontrol adımı | Test kodu, o anda kullanılan test adı ve adım sonucu. Eski genel kontrollerin mevcut sonucu korunur. |
| Garanti ve garanti bağlantısı | Başlangıç teslim günüdür. Bitiş günü personel tarafından belirlenir. Açık servis kaydı, gerekçeyle aynı cihazın daha önce teslim edilmiş ve kabul gününde kapsamda olan bir onarımına bağlanabilir. |

### Servis kabulü ve durum kuralları

1. Servis kabulü bir cihaz kimliği ve temizlenmiş arıza açıklamasıyla başlar. Boş açıklama, alan sınırını aşan metin veya bulunamayan cihaz kaydı işlemi durdurur.
2. Yerel takip numarası veritabanı kimliğinden türetilir. İlk kayıt `RT-000001` biçiminde görünür. Geçersiz veya bulunamayan numara kullanıcıya anlaşılır bir mesajla gösterilecek.
3. İzinli sıra **Alındı → İnceleniyor → Onarım tamamlandı → Teslim edildi**. Durum değişiklikleri `ServiceRequest` metotlarından geçer. Onarım tamamlanırken yapılan işlem yazılır. Teslim, ekrandaki onaydan sonra kaydedilir. Geçişler önceki durum kaydından daha eski bir zamanla yapılamaz.
4. Güncel durum ve yeni tarihçe satırı aynı kaydetme işleminde yazılır. Bir başka işlem durumu değiştirmişse eski veriyi kullanan güncelleme reddedilir. Arayüz bu sonucu gösterip güncel kaydı yeniden yükleyecek.
5. Servis geçmişine bağlı cihazın fiziksel silinmesini veritabanı engeller. Akademik CRUD demosunda bağlı kaydı bulunmayan bir cihazla silme gösterilecek. Kod ve arayüzde diğer silme davranışları dar kapsamlı testlerle doğrulanacak.
6. İş emri açık ya da incelenen bir servis kaydında kaydedilebilir. Hedef tarih kabul gününden önce olamaz. Hedef günü geçmiş ve onarımı tamamlanmamış kayıt geciken onarım sayılır. Teslim bekleyen onarımlar açık işler içinde kalır.
7. Kaydedilen teklif kalemleri sabit kalır. Yeni sürüm, son teklifin kararı kaydedildikten sonra açılabilir. Bir teklifin müşteri kararı bir kez kaydedilir. Son teklif onaylıysa onarım tamamlanabilir. Teklif bulunmayan iş emirlerinde mevcut servis akışı sürer.
8. Yalnızca kullanılabilir miktar ayrılabilir. Tüketim, ayrılan miktardan ve fiziksel stoktan düşer. Varsa son teklif kullanım öncesinde onaylanmalıdır. Kullanılan adet sınırına kadar iade, açık iş emrinde fiziksel stoğu geri ekler. Rezervasyon bırakılmışsa onarım tamamlanamaz.
9. Kalite kontrol, son onarım adımına bağlanır. Arıza tekrar kontrolü, dış kondisyon ve arıza kategorisinin gerektirdiği işlev testi sonuçlandırılır. Bir test kalırsa bulgu girilir. Son kontrolü başarısız cihaz atölyeye geri alınabilir. İş emri ve parça işlemleri yeniden açılır. Yeni kontrol yeni onarım tamamlandıktan sonra kaydedilir. Teslim için son onarımın en güncel kontrolü başarılı olmalıdır. Önceki onarım notları ve kontrol sonuçları korunur.
10. Garanti kaydı, teslim edilmiş her onarıma en fazla bir kez girilir. Yeni kaydın kabul anı önceki teslimden sonra veya aynı anda olmalıdır ve garanti bitiş günü dahildir. Garanti kaydı ve bağlantı sırasında onarım veya teslim durumu otomatik değişmez.
11. Rapor dönemi yerel takvim günlerine göre hesaplanır. Kabuller model ve kategoriye göre gruplanır. Her kabul, aynı cihaz ve kategoride kabul anından önce teslim edilmiş en yakın onarıma dayanarak en fazla bir tekrar sayılır. Kategorisiz kabuller ayrı grupta görünür. Ortalama süre, dönem içinde teslim edilen kayıtların kabul anından teslim anına kadar geçen süresidir.
12. Fiziksel durum ve aksesuar bilgileri servis kabulüyle aynı kaydetme işleminde yazılır. Görünür hasar seçilmişse açıklama gerekir. Mevcut kayıtlar için geçmişte alınmamış kabul bilgisi üretilmez. Kabul ekranındaki taslak cihaz değiştiğinde temizlenir.

## OOP ve ders anlatımı

| Kavram | Kullanım |
| --- | --- |
| Sınıf ve nesne | `Customer`, `Device`, `ServiceRequest` ve `ServiceStatusChange` gerçek sistemdeki farklı sorumlulukları temsil eder. |
| Kapsülleme | Durumun setter’ı kapalıdır. İzinli davranış metotla uygulanır ve tarihçe dışarıya salt okunur sunulur. |
| Arayüz ve çok biçimlilik | `ServiceIntake`, `IServiceRequestStore` üzerinden çalışır. SQLite uygulaması bu arayüzü gerçekleştirir. Testlerde denetlenen bir `TimeProvider` uygulaması kullanılır. |
| Koleksiyon ve generic tip | Durum geçmişi tipli bir koleksiyondur. EF Core model eşlemesi ve dosya üzerinde çalışan testler aynı sınıfları kullanır. |
| İstisna yönetimi | Geçersiz giriş ve durum değişiklikleri iş kuralı seviyesinde reddedilir. Masaüstü arayüzü bilinen hataları yakalayıp Türkçe geri bildirim verecek. |

## AI, test ve teslim kuralları

- Akademik AI işlevi, arıza açıklaması ve teknisyen notundan kısa bir özet üretir. Uygulama müşteri kartını ve iletişim alanlarını model isteğine eklemez. İstek aynı bilgisayardaki Ollama ve `gemma3:4b` modeline gider. Personel özeti inceler. Sağlayıcı hata verdiğinde servis kabulü ve kayıt görüntüleme kullanılabilir kalır. Demo sentetik kayıtlara dayanır.
- Tekrar incelemesi seçilen kabulü ve rapordaki önceki onarımı yeniden sorgular. Aynı cihaz, kategori ve önceki teslim doğrulandığında model iki takip numarasıyla birlikte şikâyet, teşhis ve onarım notunun en fazla 240 karakterlik bölümlerini alır. Çıktı gözlem ve kontrol önerisi olarak ekranda sunulur. İnceleme işlemi veritabanına yazmaz.
- Her görev ilgili föy kimliklerini, kabul ölçütünü ve çalıştırılan kontrolleri kaydeder. Bir iş kuralı ve veri katmanı değişikliği testle, ekran değişikliği Windows üzerinde uygulamalı demoyla doğrulanır.
- Git geçmişi gerçek geliştirme adımlarını gösterir. GitHub’da öğretim elemanının erişimi ve temiz klondan kurulum teslim öncesi kontrol edilir. Örnek veriler sentetik, lisans ve gizli değerler yerel kalır.
- Rapor, föydeki başlıklarla birlikte veri ve sınıf şemalarını, ekran görüntülerini ve AI kullanımını içerir. Öğrenci servis akışını, kapsüllemeyi ve ilişkileri canlı demoda kendi örneğiyle açıklayabilmeli.

## Kurumsal dönüşüm

**İnceleme tabanı** `62022c5` · 10 Aralık 2026. [Onay ve uygulama notu](#toplu-onay-paketi) E0 kararlarını gösterir.

RepairTwin AI, teknik servis işletmesinde cihaz kabulü, iş emri, parça, kalite, teslim ve garanti geçmişini tek operasyon zincirinde birleştirecek. İlk ticari pilot için hedef, bir işletmenin birden fazla şubesinde aynı kaydı güvenle ve yetki kapsamında kullanabilmesidir. Ürün kapsamının sırası işlem değeri, teknik bağımlılık, veri ve güvenlik riski, föyün korunması ve ticari gereklilik üzerinden belirlenir.

### Current State Audit · Mevcut durum denetimi

| Denetim | Bu çalışmada gözlenen kanıt |
| --- | --- |
| Depo ve bağımlılıklar | Denetim tabanında temiz `main`, `62022c5`, 72 takip edilen dosya ve dört proje vardı. Uzak depo ve tag listesi boştu. Desktop `net10.0-windows` ve DevExpress Win.Grid 25.2.12, Core/Data/Test `net10.0`, EF Core SQLite 10.0.12. Güncel proje bağlantıları [çözümde](../RepairTwin.slnx) ve [proje tanımlarında](../src/RepairTwin.Desktop/RepairTwin.Desktop.csproj). |
| Temiz derleme ve test | `git clone --local --no-hardlinks` → yerel paket kaynağıyla `dotnet restore` → `dotnet build -c Release --no-restore` → `dotnet test -c Release --no-build --no-restore`. .NET SDK 10.0.401 ile sıfır derleme hatası, `DX1000` ve `DX1001` uyarıları, **32 geçti, 0 başarısız, 0 atlandı**. Testler gerçek geçici SQLite dosyası ve HTTP modeli için sahte işleyici kullanıyor. Ağdan paket indirme veya zafiyet taraması bu komut dizisinin kapsamında değildi. [Servis testleri](../tests/RepairTwin.Tests/ServiceIntakeTests.cs) · [AI testleri](../tests/RepairTwin.Tests/OllamaServiceSummaryTests.cs) |
| Veritabanı ve migration | Temiz klonda `dotnet ef migrations has-pending-model-changes --configuration Release --no-build` fark bulmadı. EF CLI 10.0.3 ile çalışma zamanı 10.0.12 sürüm uyarısı görüldü. Önceki Windows provasına ait sentetik SQLite dosyası salt okunur açıldı. 16 iş tablosu, 8 migration kaydı, WAL, `integrity_check = ok` ve 0 yabancı anahtar ihlali. Son iki migration önceki kontrolü onarım adımına bağlayan veri dönüşümünü ve isteğe bağlı kabul bilgisi tablosunu içeriyor. Varsayılan yerel yol altında veritabanı dosyası bulunmadı. Bu bulgular incelenen sentetik kopyaya aittir. [DbContext](../src/RepairTwin.Data/RepairTwinDbContext.cs) · [Migration geçmişi](../src/RepairTwin.Data/Migrations/) |
| Canlı Windows ekranları | Temiz klonun Release uygulaması sentetik veritabanı kopyasıyla açıldı. DevExpress deneme bildirimi görüldü. Ana iş listesinde `Yeniden onarım`, kalite penceresinde başarısız kontrolün üç adımı, raporda tarih aralığı ile kaynak iş listesi, stokta boş katalog ve son 100 hareket alanı görüldü. Bu turda bu ekranlarda iş verisi yazılmadı. Kabul, teklif, iş emri, cihaz geçmişi ve yardımcı diyaloglar kaynak koddan değerlendirildi. Bunların tüm etkileşimleri bu turda yeniden oynatılmadı. [Ana ekran](../src/RepairTwin.Desktop/IntakeForm.Layout.cs) · [Kalite](../src/RepairTwin.Desktop/QualityForm.cs) · [Stok](../src/RepairTwin.Desktop/InventoryForm.cs) · [Rapor](../src/RepairTwin.Desktop/WorkshopReportForm.cs) |
| Akademik ortam | Orijinal föy beş fiziksel sayfa olarak metinden ve görüntüden yeniden okundu. §2.5 ve §7 AI çalışmasının korunmasını gerektirir. Yerel envanterde Visual Studio Community 2022 17.14.36518.9 bulundu. Visual Studio 2026 Designer, geçerli teslim/dağıtım lisansı, öğretim elemanının GitHub erişimi ve nihai rapor açık. [Föy eşlemesi](TRACEABILITY.md) · [Mevcut demo](teslim/CANLI_DEMO.md) |

**Durum sözlüğü.** Tamamlanmış ve doğrulanmış, belirtilen dar prototip davranışının test veya canlı kanıtı bulunduğu anlamına gelir. Kısmen geliştirilmiş, bugünkü çalışan parçayla birlikte kurumsal boşluk bulunduğunu belirtir. Eksik, incelenen kaynakta işlev bulunmadığı anlamına gelir. Yeniden tasarlanması gereken, çalışan yaklaşımın hedef kullanıcı veya veri hacmi için değişeceğini gösterir. Teknik borç içeren, bugün çalışan ancak genişletmeyi zorlaştıran tasarımdır. Gereksiz veya tekrar eden, birleştirmeye açık ve kanıtı gösterilebilen tekrarları işaretler. Doğrulanamayan, bu incelemenin test veya ortam sınırının dışındadır.

| Mevcut yetenek veya bulgu | Durum | Kanıt ve sınır |
| --- | --- | --- |
| Cihaz CRUD, kabul, numarayla bulma, durum geçmişi | Tamamlanmış ve doğrulanmış | `DeviceCanBeEditedAndDeletedWithoutDeletingItsCustomer`, `InvalidIntakeDoesNotCreateARequest`, `IntakeAndInspectionSurviveReopeningTheDatabase`. `Customer` ekleme ve cihaz ilişkisi var. Müşteri profili, birleşik kayıt ve iletişim geçmişi ayrı boşluk. [IntakeWorkspace](../src/RepairTwin.Data/IntakeWorkspace.cs) · [Servis testleri](../tests/RepairTwin.Tests/ServiceIntakeTests.cs) |
| Fiziksel durum, aksesuar ve görünür hasar açıklaması | Tamamlanmış ve doğrulanmış | `IntakeConditionIsValidatedAndSavedOnlyForItsOwnServiceRequest`. Açılışa bağlı tek kayıt. Randevu, fotoğraf, imzalı belge ve sihirbaz yok. [IntakeCondition](../src/RepairTwin.Core/IntakeCondition.cs) |
| İş emri, teknisyen, öncelik ve hedef gün | Kısmen geliştirilmiş | Atama, gecikme sınırı ve eski revizyon testi geçiyor. Bir talebe tek çalışma emri ve bir teknisyen bağlanıyor. Vardiya, beceri eşleşmesi, bekleme nedenleri ve süreç şablonu yok. [WorkOrder](../src/RepairTwin.Core/WorkOrder.cs) · [WorkshopWorkspace](../src/RepairTwin.Data/WorkshopWorkspace.cs) |
| Parça/işçilik teklifi ve müşteri kararı | Tamamlanmış ve doğrulanmış | Sürüm, kuruş cinsinden hesap, değişmez karar ve son onayın onarımı engellemesi test edildi. Kurumsal fiyat listesi, döviz, karar veren kullanıcı, kanal ve onay kanıtı ayrı kapsam. [ServiceQuote](../src/RepairTwin.Core/ServiceQuote.cs) · [QuoteWorkspace](../src/RepairTwin.Data/QuoteWorkspace.cs) |
| Tek stok bakiyesi, rezervasyon, kullanım, iade | Tamamlanmış ve doğrulanmış | Başka işin rezervasyonu kullanılamıyor. Hareket ve bakiye tek işlemde yazılıyor. Kurumsal depo, lot, uyumluluk, transfer, maliyet ve tedarik yok. [PartInventoryWorkspace](../src/RepairTwin.Data/PartInventoryWorkspace.cs) · [StockPart](../src/RepairTwin.Core/StockPart.cs) |
| Kalite, başarısız test sonrası yeniden onarım ve teslim | Tamamlanmış ve doğrulanmış | `FailedChecklistReopensTheWorkshopAndRequiresASeparateRepairBeforeDelivery` ve eski kontrol migration testi geçiyor. Önceki bulgu canlı ekranda görüldü. Şablonlar sabit koddan geliyor, kanıt dosyası ve kontrolü yapan kullanıcı kaydı yok. [QualityChecklist](../src/RepairTwin.Core/QualityChecklist.cs) · [QualityWorkspace](../src/RepairTwin.Data/QualityWorkspace.cs) |
| Garanti ve aynı cihazın önceki onarımı | Kısmen geliştirilmiş | Aynı cihaz, kapsam başlangıcı/bitişi, farklı cihazın reddi SQLite testinde geçiyor. Parça/işçilik kapsamı, sözleşme, talep değerlendirme kararı ve satıcı garantisi yok. [ServiceWarranty](../src/RepairTwin.Core/ServiceWarranty.cs) · [ServiceHistoryWorkspace](../src/RepairTwin.Data/ServiceHistoryWorkspace.cs) |
| İş kuyruğu sayaçları ve atölye raporu | Kısmen geliştirilmiş | Dönem teslimi, ortalama teslim süresi ve aynı cihaz/kategori tekrar kanıtı test edildi. Rapor canlı açıldı. Şube, SLA, zaman dilimi ve yetki boyutları bulunmuyor. Açık/geciken sayısı anlık, teslim süresi seçili döneme bağlı. [WorkshopReports](../src/RepairTwin.Data/WorkshopReports.cs) |
| Yerel AI özeti ve iki kaydın karşılaştırılması | Kısmen geliştirilmiş | Sabit Ollama adresi ve model. İstek yapısı, boş ve kesik yanıt testleri bu tur geçti. Gerçek model sonucu önceki provada kaydedilmiş. Bu turda yerel model tekrar çağrılmadı. Teknik serbest metinde istemciye model öncesi kişisel veri maskelemesi görünmüyor. Arama indeksi, model kalite ölçümü ve geri bildirim yok. [OllamaServiceSummary](../src/RepairTwin.Data/OllamaServiceSummary.cs) · [Önceki prova kaydı](../STATUS.md#son-doğrulama) |
| Masaüstü navigasyonu ve veri yükleme | Yeniden tasarlanması gereken | `IntakeForm` liste, kabul, iş emri, durum, AI ve modal yönlendirmeyi yönetiyor. Liste veritabanından toplu alınıp istemcide süzülüyor. Canlı dar görünümde uzun durum ve teknisyen değerleri kesiliyor. Stok ekranındaki boş liste yalnızca kolonları gösteriyor. [IntakeForm](../src/RepairTwin.Desktop/IntakeForm.cs) · [IntakeWorkspace](../src/RepairTwin.Data/IntakeWorkspace.cs) |
| Transaction, eşzamanlılık ve operatör zamanı | Teknik borç içeren | Durum ve iş emri revizyonu gibi eşzamanlılık korumaları var. Farklı işlemler ayrı SQLite transaction’ı açıyor. Veritabanı değiştirilirken son parça/son teklif/teslim yarışının PostgreSQL’deki davranışı test edilmeli. Hedef gün ve garanti günü makine saat dilimine bağımlı. [DbContext](../src/RepairTwin.Data/RepairTwinDbContext.cs) · [ServiceIntake](../src/RepairTwin.Application/ServiceIntake.cs) · [ServiceWarranty](../src/RepairTwin.Core/ServiceWarranty.cs) |
| Ortak UI ve ölçüm kuralları | Gereksiz veya tekrar eden | Stok ve rapor formlarında benzer `BindGrid`, formlarda ayrı yükleme/hata deseni var. Gecikme ölçütü ana ekranda `WorkOrder.IsOverdue`, rapor sorgusunda ayrı koşulla hesaplanıyor. Ortak davranışı ilk gerçek kullanımda çıkar. Her onarımın değişmez geçmiş fişi ile güncel not alanı iki farklı amaca hizmet ediyor. [InventoryForm](../src/RepairTwin.Desktop/InventoryForm.cs) · [WorkshopReportForm](../src/RepairTwin.Desktop/WorkshopReportForm.cs) · [WorkshopReports](../src/RepairTwin.Data/WorkshopReports.cs) |
| Şirket, şube, kullanıcı/rol, audit, satın alma, finans, SLA, bakım ve portal | Eksik | Çözüm ve iş tablosu envanterinde karşılığı yok. `Technician` tanım kartı ve `ServiceStatusChange` süreç tarihçesi mevcut. [DbContext](../src/RepairTwin.Data/RepairTwinDbContext.cs) · [Servis tarihçesi](../src/RepairTwin.Core/ServiceStatusChange.cs) |
| Ticari lisans, kurulum/güncelleme, felaket kurtarma, güvenlik ve hacim | Doğrulanamayan | Bu tur lisans uyarıları ve deneme bildirimi gözlendi. Kurumsal yük, kullanıcılar arası izolasyon, bağımlılık taraması, PostgreSQL, paket kurulum/kaldırma ve yedekten dönüş için test sonucu yok. [Başlangıç kodu](../src/RepairTwin.Desktop/Program.cs) · [Paket tanımı](../src/RepairTwin.Desktop/RepairTwin.Desktop.csproj) |

### Gap Analysis · Öncelikli boşluklar

| Öncelik | Boşluk | Neden önce | Kapatma kanıtı |
| --- | --- | --- | --- |
| P0 | Yetki ve şirket/şube/depo sınırı | Stok, ödeme, belge ve AI araması aynı kapsam hatasını büyütür. | Başka şirket ve yetkisiz şube için arama, ayrıntı, işlem, dışa aktarım ve AI kaynaklarına erişim reddedilir. Erişim kararı API testinde görülür. |
| P0 | Kurulum, lisans, geçiş, yedek ve geri dönüş | Bugün uygulama açılışında SQLite şeması yükseltiliyor. Pilotun veri ve işletim sorumluluğu ayrılmalı. | İki bağımsız prova, kaynak-hedef veri uzlaştırması, yedekten dönüş, sürüm uyumluluğu ve lisans doğrulaması. |
| P0 | Çok kullanıcılı işlem bütünlüğü | Stok, teklif ve teslim birbirine bağlı. Çift işlem veya eski ekran üretim hatası doğurur. | Paralel rezervasyon, aynı isteğin tekrarı, onay–tüketim ve teslim–yeniden onarım yarış testleri. |
| P1 | Operasyon akışı ve kullanıcı deneyimi | Yoğun serviste tekrar eden modal geçiş ve uzun listeler işleri zorlaştırır. | Aynı gerçek görevle mevcut ve yeni ekranı kıyaslayan kullanıcı provası, belge/kanıt ve kaydetme durumu görünür. |
| P1 | Tedarik, maliyet, SLA ve güvenilir ölçüm | Planlama ve kârlılık güvenilir tarih, kapasite, fiyat ve hareket kayıtlarına dayanır. | Kısmi mal kabulü ve ters hareketler, maliyet uzlaştırması, vardiya ve SLA takvimi senaryosu. |
| P2 | Öneri ve karar destek sistemleri | Kalite, arıza, fiyat ve iş gücü verileri öneriyi ölçülebilir kılar. | Etiketli vaka seti, deterministik karşılaştırma, kaynak kanıtı, insan kararı ve şirket izolasyonu. |

### Target Product Architecture · Hedef ürün mimarisi

**Öneri.** WinForms ve DevExpress birincil istemci. Pilot için bir işletme ve birden çok şube destekleyen tek dağıtılabilir ASP.NET Core modüler monolit ve PostgreSQL. Akademik ve tek istasyonlu profil yerel SQLite ile çalışır. Sunucu profili ayrı bir çalışma biçimidir. Yerel işlem ile API aynı kullanım senaryosu kurallarından geçer. İki profil aynı işi eşzamanlı olarak farklı veritabanlarına yazmaz. Kurumsal istemci veritabanına doğrudan bağlanmaz. [Katmanlar ve modüler monolit](https://learn.microsoft.com/en-us/dotnet/standard/modern-web-apps-azure-architecture/common-web-application-architectures)

```mermaid
flowchart LR
    W["WinForms + DevExpress"]
    L["Yerel çalışma profili"]
    A["ASP.NET Core API"]
    U["Uygulama modülleri ve kullanım senaryoları"]
    D["C# domain kuralları"]
    S[("SQLite")]
    P[("PostgreSQL")]
    F["Belge deposu ve arka plan işleri"]
    M["Onaylı yerel model sağlayıcısı"]
    W --> L --> U
    W --> A --> U
    U --> D
    U -->|Yerel bağdaştırıcı| S
    U -->|Sunucu bağdaştırıcı| P
    U --> F
    U --> M
```

| Modül sınırı | Sahip olduğu kayıt ve kurallar | Doğrulanacak iş akışı |
| --- | --- | --- |
| Organizasyon ve erişim | Şirket, şube, departman, depo, kullanıcı üyeliği, kapsamlı rol/izin ve audit olayı. Müşteri şirket çapında, sipariş ve stok şube/depo kapsamında değerlendirilir. | Şube dışı kaydı görüntüleme/yazma engellenir. Şube transferi iki kapsamda da yetki ister. |
| Müşteri ve cihaz | Customer 360 profili, iletişim tercihleri, cihaz kimlikleri, sahiplik tarihçesi, ilişkili servis ve garanti görünümü. | Mükerrer müşteri ve cihaz eşleşmesi kullanıcıya açıklanır. Geçmiş sahiplik ve kabul izi korunur. |
| Servis, atölye ve planlama | Servis kaydı, bağlı iş emri ve görevler, sürümlü geçişler, randevu, vardiya, beceri, kapasite, bakım ve SLA takvimi. | İş emri taşınır veya yeniden atanır. Tüm yollar aynı geçiş yetkisine ve kurallarına tabi olur. Mevcut bire bir iş emri bağı pilotta korunur, birden çok görevle ihtiyaç ölçülür. |
| Stok ve satın alma | Ürün kataloğu, parça uyumluluğu, depo bakiyesi ve hareketi, lot/seri, tedarikçi, sipariş, kısmi mal kabulü ve iade. | Bakiye hareketlerden uzlaşır. Uyum, lot ve yetkili onay denetlenir. Tekrar gönderilen mal kabulü ikinci stok hareketi üretmez. |
| Ticari ve finansal işlemler | Teklif revizyonu, fiyat ve vergi/indirim anlık görüntüsü, onay kaydı, tahsilat/iade, maliyet ve kârlılık temeli. | Teklif ile gerçekleşen ödeme ve maliyet ayrı kayıtlar. Parça, işçilik ve dış hizmet maliyeti tanımlı politika ile izlenir. Düzeltme ters hareketle görünür. İlk sürümün muhasebe entegrasyonu kapsamı ayrıca onaylanır. |
| Kalite, garanti ve belgeler | Sürümlü test şablonu, onarım denemesi, kanıt, garanti kapsamı/kararı, kabul ve teslim belgesi, iletişim kaydı. | Eski test şablonu ve belge sürümleri tekrar açılabilir. Son deneme geçmeden teslim yapılamaz. Dış gönderimde ya da çıktı paylaşımında yetki denetlenir. |
| Analitik, AI ve entegrasyonlar | Okuma projeksiyonları, ölçüm kataloğu, yetkili vaka araması, AI değerlendirmesi ve entegrasyon teslim kayıtları. | Kaynağa gidilebilir. Güvenilir olmayan sonuçla öneri üretilmez veya eksik veri görünür. Portal ve bildirim kendi yetki sınırıyla sonradan açılır. |

**Kod sınırları.** Mevcut Core varlıklarını ve testlerini koru. İlk geçişte bir kullanım senaryosunu Desktop ve Data içindeki bağımlılıklardan ayır. Uygulama katmanı yazma akışının yetkisini ve transaction sınırını yönetir. Domain kapsülleri iş kurallarını korur. UI, API, EF ve model istemcileri bağdaştırıcı görevi görür. Ortak ihtiyaçlar için saat, kimlik, belge ve model gibi testte değiştirilebilen arayüzler kullan. Modül içi tablo detaylarını doğrudan paylaşma. İşlem sonrası iletişim gerçekten devreye girdiğinde veritabanı destekli outbox ve idempotent işleyici kullan. Raporlar yetki kapsamına göre hazırlanan okuma modellerinden beslensin.

**OOP ve SOLID kabulü.** Her modül belirgin bir sorumluluk taşır. Servis teslimi ve stok kuralları kapsüllenerek ekrandan bağımsız test edilir. SQLite ve PostgreSQL bağdaştırıcıları aynı dış davranış testleriyle sınanır. Model sağlayıcı değişikliği arayüz veya servis durumu kodunu değiştirmeden doğrulanır. Sorgu arayüzleri ve yazma işlemleri kullanım senaryosu bazında dar tutulur. UI ve altyapı, domain davranışına ve uygulama sözleşmelerine bağımlıdır.

**Veri kuralları.** Yetkili kullanıcı ve kapsam sunucuda belirlenir, istemci seçimi sadece görünüm bağlamıdır. Benzersiz kayıt kodları ve yabancı anahtarlar şirket kapsamını gözetir. İş emri, teklif, kontrol ve stok hareketi kendi kimliğini, bağlantısını ve sırasını korur. Kritik durum değişikliğinde eski sürüme karşı monoton revizyon ve tekrarlanan isteğe karşı işlem anahtarı kullanılır. Terminal adımlar ve kalite/garanti/para kuralları yapılandırılabilir süreçte de uygulanır. Kapalı iş iptalinde gerekçe, rezervasyon çözümü ve audit atomik yazılır. Gün başı ve SLA hesapları şubenin takvimine göre yapılır.

**Güvenlik ve işletim.** İlk rol örnekleri kabul, teknisyen, atölye sorumlusu, depo, finans, şirket yöneticisi ve salt okunur denetçi. İzin olay + kaynak + kapsam üzerinden doğrulanır. Audit kaydı aktör, şirket/şube, işlem, kaynak, zaman, sonuç, ilişkilendirme kimliği ve gerekli redakte değişiklik özetini içerir. Uygulama süreç geçmişini kullanıcı denetim kaydıyla ilişkilendirir. Kimlik sağlayıcısı seçimi, servis kimliği, dosya erişimi, işletim ortamı ve veri saklama süreleri pilot tasarımında karara bağlanır. TLS, merkezi sır yönetimi, şifreli yedek, yedek geri yükleme provası ve imzalı kurulum ön koşuldur. Başarısız yedek, API ve migration sağlık kontrolleri ölçülür. Lisans uyarılı yapı dağıtım için kabul edilmez. [Kaynak bazlı yetkilendirme](https://learn.microsoft.com/en-us/aspnet/core/mvc/security/authorization/resource-based?view=aspnetcore-10.0) · [DevExpress lisans anahtarı](https://docs.devexpress.com/GeneralInformation/405494/trial-register/set-up-your-dev-express-license-key?v=25.2)

Şirket ve şube kapsamı sorgu ve yabancı anahtarla uygulanır. PostgreSQL satır politikaları erişim modeline ek koruma olarak değerlendirilebilir. Denenirse uygulama veritabanı rolü ve tablo sahibi davranışı, servis kimliği ve bağlantı havuzunda kapsamın temizlenmesi ayrıca test edilir. Belge araması, AI verisi, rapor dışa aktarımı ve arka plan işleri de aynı kapsamı taşır. [PostgreSQL satır politikaları](https://www.postgresql.org/docs/current/ddl-rowsecurity.html)

**AI ürün davranışı.** Önce Fault Intelligence için doğrulanmış arıza sınıfları ve Repair Memory için izinli, sonuçlandırılmış vaka araması. Repair Memory ilk halinde model, kategori, belirti, kullanılan parça ve sonucu puanlar. Anlamsal indeks ancak vaka aramasına ölçülen katkısı varsa eklenir. RepeatGuard aynı cihazın geri dönüşünü, garanti talebini ve model bazında tekrarlanmayı ayrı ölçer. Smart Dispatch beceri, vardiya, kapasite ve SLA kısıtlarından gerekçeli atama önerir. Repair or Replace parça bulunabilirliği, onarım maliyeti, cihaz değeri, tekrar riski ve eksik veriyle senaryo üretir. Profit Intelligence doğrulanmış gelir ve maliyet, Service Simulator ise sentetik ya da ayrılmış işlem kopyası üzerinde çalışır. Repair Copilot yalnızca yetkili kaynakları gösterir, alıntıları doğrular ve yetersiz kanıtta öneriyi bırakır. AI, atama, fiyat, ödeme, garanti ve teslim kararını kendiliğinden uygulamaz. İnsan onayı, sınırlı veri, maskeleme, kaynak kapsamı, sağlayıcı/model/istem sürümü, gecikme ve kabul edilen öneri oranı izlenir. Akademik Ollama senaryosu korunur. Gerçek işletme verisini bulut modele aktarma ayrı onaya bağlıdır.

### UI/UX Redesign Plan · Arayüz tasarımı

| Akış | Ekran ve kontrol önerisi | Başarı ölçütü |
| --- | --- | --- |
| Ortak kabuk | Sol modül gezintisi, üstte şirket/şube bağlamı ve kapsamlı arama, içerikte çalışma listesi ve detay. DevExpress gezinme ve grid bileşenleri ilk spike’ta doğrulanır. | Kapsam görünür. Geri dönüşte filtre, seçili satır ve açık sekme korunur. Yetkisiz aksiyon arayüzde görünmez ve API’de reddedilir. |
| Operasyon merkezi | Açık iş, teslim, testte bekleyen, parça bekleyen ve SLA riski kartları. Şube, ekip, dönem, durum filtresi ve kaynağa geçiş. | Kartta dönem, birim ve tanım görülür. Kart tıklanınca aynı filtreyle kayıt listesi açılır. Anlık sayılar ve dönemsel ölçüler açıkça adlandırılır. |
| Kabul ve müşteri/cihaz | Müşteri ve cihaz ara/seç → kabul ayrıntıları ve aksesuar → fiziksel durum/kanıt → özet ve kaydet. Customer 360 ve Device DNA sekmeli ayrıntılarla bağlı geçmişi gösterir. | Benzer müşteri/seri önceden görülür. Geri gidince taslak kalır, cihaz değişince o cihaza ait taslak alanlar doğrulanır. Kullanıcı kaydetmeden fotoğraf veya fiş gönderilmez. |
| Atölye panosu ve planlama | Grid ve Kanban aynı iş emri sorgusundan beslenir. Kartta takip no, atanmış kişi, öncelik, termin ve bekleme nedeni. Takvim, vardiya ve görev çakışmasını gösterir. | Sürükle-bırak ve klavye eşdeğer geçiş üretir. Kural veya revizyon hatasında kart eski sütunda kalır ve açıklama görülür. |
| Stok ve finans | Gridlerde sunucu tarafı arama/sayfalama, kayıtlı filtre, depo/lot ve kaynak hareketi kapsama göre gösterilir. Finans ödeme ve maliyet olaylarıyla uzlaşır. | Boş, yükleniyor, düşük stok, güncel olmayan kayıt ve işlem sonucu durumları okunabilir. Dışa aktarma ekranla aynı filtreyi ve erişim kontrolünü kullanır. |
| Kalite, garanti ve rapor | Onarım denemeleri zaman çizelgesinde, seçili denemede kontrol ve kanıt. Belge önizleme, garantide kapsam ve karar. Ölçümler sayfalanabilir, kontrollü çıktı alabilir. | Geçmiş ve son durum ayırt edilir. Test sonucu renkle birlikte metin ve simgeyle belirtilir. Başarısız kontrolün nedeni ve gereken işlem görünür. |

**Design system.** Sistem yazı tipi, modüler boşluk, durum ve aksiyon renkleri, metinle desteklenen simgeler, standart grid filtre çubuğu, form alanı/hata ve boş durum bileşenleri. Uzanması gereken metinde sarma veya tam değere erişim, alanlar için erişilebilir ad, belirgin klavye odağı, tek pencerede tutarlı Enter/Escape, 100/125/150/200% DPI ve Türkçe tarih/tutar doğrulaması. Modal pencereler kısa ve bağlamlı işlemler için kullanılır. Birden çok adıma ihtiyaç duyan işlem çalışma alanında ilerler. Kanban, Scheduler ve rapor aracı seçimi paket ve lisans denemesiyle yapılır.

Önerilen gezinme grupları Operasyon, Servis, Müşteri ve Cihaz, Atölye, Stok ve Satın Alma, Ticari İşlemler, Kalite ve Garanti, Raporlar ve Yönetim. Varsayılan açılış rolün günlük listesine gider. Atölye için DevExpress GridControl ve TileView Kanban adayları aynı iş emri verisini gösterir. Scheduler, gezinme ve rapor bileşenlerinin 25.2 uyumu, lisans kapsamı ve erişilebilirliği spike’ta ayrı ayrı doğrulanır. [DevExpress Kanban](https://docs.devexpress.com/WindowsForms/117616/controls-and-libraries/data-grid/views/tile-view/kanban-board)

**İlk tasarım sırası.** Kabul personeli, teknisyen ve atölye sorumlusu için üç görev akışı çıkar. Önce kabuk ve iş listesi, sonra kabul/iş emri ayrıntısı, son olarak takvim ve yönetim görünümü. Pilot hedefleri aday değerlerdir: klavyeyle kesintisiz kabul, 1366×768’de kritik eylem erişimi, önerilen temsili yükte iş listesinin P95 ilk açılışı 2 saniyenin altında. Veri hacmi ve cihaz hedefi pilot işletmeyle doğrulanır. Canlı kullanım testiyle okunabilirlik, yanlış işlem ve geri dönüşler ölçülür.

### Veritabanı geçiş stratejisi

| Seçenek | Uygun olduğu koşul | Bedel ve sınır | Karar önerisi |
| --- | --- | --- | --- |
| WinForms + doğrudan yerel SQLite | Akademik demo, tek istasyon, yerel sentetik prova. | Dosya düzeyinde yönetim ve sağlayıcı farkları. Paylaşılan ağ dosyası çok istasyonlu pilot profili olarak kullanılmaz. | Yerel sürümü ve sekiz migration’ı koru. [SQLite ağ dosyası](https://www.sqlite.org/useovernet.html) · [EF SQLite sınırları](https://learn.microsoft.com/en-us/ef/core/providers/sqlite/limitations) |
| WinForms + ASP.NET Core + sunucuda SQLite | API akışını sentetik veriyle hızlı sınamak. | API sınırını doğrular. PostgreSQL izolasyonunu, yazma yarışını ve kurtarma tasarımını doğrulamaz. | İhtiyaç varsa tersine çevrilebilir deneme ortamı. |
| WinForms + doğrudan PostgreSQL | Ağdaki veritabanına istemciyle bağlanan sınırlı prototip. | Veritabanı sırları ve erişim dağıtımı istemciye yayılır. İş kuralları ve entegrasyonlar sürüm dağınıklığına açık kalır. | Ticari pilot için API üzerinden bağlantı tercih edilir. |
| WinForms + ASP.NET Core + PostgreSQL | Çok kullanıcı, şube/depo kapsamı, merkezi yetki, yedek ve entegrasyon. | Sunucu işletimi, kimlik, Npgsql uyumu, kesinti ve iyileşme süreçleri gerekir. | Hedef pilot profili. PostgreSQL sürümü ve EF sağlayıcısı uyumu spike’a bağlı. [PostgreSQL eşzamanlılık](https://www.postgresql.org/docs/current/explicit-locking.html) |

1. **Kaynağı sabitle.** Kullanıcı onayından sonra çalışan commit’i etiketle, kaynak dosya ve migration sürümünü kayda al. Kopyayı SQLite Online Backup ile çıkar veya bağlantıların kapandığı doğrulanmış durdurmada tutarlı yedek al. Dosya bütünlüğü, FK, tablo sayımı, ana veriler, stok hareket toplamları ve teklif/kalite/garanti ilişkilerini kontrol et. Asıl dosya korunur. [SQLite Online Backup](https://www.sqlite.org/backup.html)
2. **Sağlayıcıları ayır.** SQLite migration zincirini ve demo başlangıcını koru. PostgreSQL için kendi ilk şemasını ve migration setini üret. Aktarım için tekrarlanabilir, hata raporlayan ve staging hedefine yazan araç tasarla. Salt okunur kaynak kopyasına karşı çalıştır. Bir denemeyi yeniden çalıştırmak ikinci iş kaydı üretmemeli. Sunucu şema güncellemesini kontrollü dağıtım adımı yürütür. [EF sağlayıcı başına migration](https://learn.microsoft.com/en-us/ef/core/managing-schemas/migrations/providers)
3. **Dönüşüm eşlemelerini kanıtla.** Tek eski dosyayı açıkça atanmış bir şirket, şube ve depo kapsamına eşle. Eski `RT-` numarasını, kimlik bağlantılarını, onarım deneme sırasını, teklif sürümünü ve kuruş toplamını aynen sakla. Birden çok kaynakta çakışma varsa kaynak kimliği + eski ID ile kayıtlı eşleme, operatör kararı ve deneme sonucu tut. PostgreSQL kimlik dizilerini doldurulan en büyük ID’ye göre ayarla. Tarih günü alanlarını `date`, UTC olaylarını UTC zaman türüyle değerlendir. SQLite 100 ns tick değerinin PostgreSQL zaman hassasiyetiyle farkını hesaba kat. İçe alınan ham tick değeri veya eşleme kaydı korunur, olay sırası ayrı belirleyiciyle korunur. Mevcut fiyatlar TRY/kuruş varsayımı doğrulandıktan sonra taşınır. Mevcut olmayan maliyet, ödeme, aktör ve kalite adımı alanları için verinin bilinmediği işaretlenir. [Npgsql tarih ve zaman](https://www.npgsql.org/doc/types/datetime.html)
4. **Uzlaştır ve prova et.** Tablo ve kapsam sayımı, istisna ve FK listesi, kimlik eşlemesi, örnek bütüncül kayıt, teklif tutarı, stok fiziksel/ayrılmış toplamı, garanti ilişkisi ve en son kontrol karşılaştırılır. Kritik kayıt kaybı veya açıklanmamış fark kabul edilmez. Hem SQLite hem PostgreSQL üzerinde aynı iş davranışı, saat dilimi ve eşzamanlılık test edilmeden pilot veri aktarımı yapılmaz.
5. **Kesim ve geri dönüş.** Onaylı bakım penceresinde eski yazmaları durdur, son yedeği al, staging aktarımını ve kısa kabul senaryosunu çalıştır. Geçişte tek yazma kaynağı kullanılır. Kontrol başarısızsa yönlendirmeyi geri alıp korunan SQLite yedeğiyle aç. PostgreSQL’de yeni iş yazıldıysa dönüş öncesi farkı dışa al ve uzlaştır. Yeni kayıt kaybını önleyen geri dönüş usulü ayrıca onaylanır. Kaynak dosya saklama süresi onaylanıncaya kadar korunur.
6. **İşlet.** PostgreSQL için şifreli tam yedek, gerekli ise WAL arşivi, ayrı ortamda geri yükleme ve alarm. Müşteriyle RPO ve RTO belirle. Pilot prova adayları 15 dakika veri kaybı sınırı ve 2 saat hizmete dönüş. Bu değerler kapasite ve geri yükleme deneyiyle ölçülür. [PostgreSQL zaman noktasına geri dönüş](https://www.postgresql.org/docs/current/continuous-archiving.html)

### Toplu onay paketi

**Onay durumu.** Kullanıcı K1–K6 önerilerinin tamamını onayladı. K4’teki gerçek veri aktarımı ve üretim kesimi için ayrı onay geçerlidir. E0 için doğrulanmış akademik kaynak `62022c5`, yerel `academic-baseline` etiketiyle korundu.

| Karar | Öneri | Ertelenirse veya değişirse etkisi |
| --- | --- | --- |
| K1 · Dağıtım | WinForms/DevExpress + ASP.NET Core modüler monolit + PostgreSQL’i ticari pilot hedefi yap. SQLite akademik ve yerel çalışma profili olarak korunur. | API ya da PostgreSQL pilot dışında kalırsa ortak kullanım senaryosu sınırı yine kurulabilir. Kurumsal çok kullanıcılı hedef ve iş takvimi değişir. |
| K2 · Organizasyon ve kimlik | Pilot bir işletme ve birden çok şube. Şirket/şube kapsamını ilk günden şemada ve kullanım senaryosunda uygula. Kimlik sağlayıcısı kurulum modeli belli olunca seçilir. | Paylaşımlı SaaS veya birden çok işletme çalışan ilk dağıtım istenirse kimlik, izolasyon, izleme ve veri göçü yükü yükselir. |
| K3 · İlk pilot teslimi | Temel güvenlik/veri sınırı + operasyon merkezi + kabulden teslime tek tamamlanmış iş. Önce bu akış gerçek kullanıcıyla sınansın. | Eşzamanlı olarak satın alma, finans ve portal açılırsa doğrulama alanı büyür. Bağımlılıklar ve geri dönüş senaryoları artar. |
| K4 · Veri geçişi | İlk yetki sentetik kopyada PostgreSQL şema ve aktarım provası ile sınırlı. Veri taşıma, üretim kesimi, lisans/yayın değişiklikleri ve geri dönüş işletme bazında ayrıca onaylanır. | Kaynak veri, sahiplik veya kimlik eşlemesi belirsizken saha geçişi bekler. |
| K5 · Ticari sınır | Teklif, iç tahsilat, maliyet ve kârlılık ilk ticari finansa girer. Muhasebe/e-belge ve dış gönderim ayrı ürün kararı. İşlem maliyet yöntemi, fiyat yetkileri ve iade usulü finans senaryolarında onaylanır. | İlk günden harici entegrasyon seçilirse sağlayıcı sözleşmesi, hata yönetimi ve mutabakat bağımlılığı eklenir. |
| K6 · AI ve veri | Yerel/kurum içi sağlayıcıyla başla. Kanıtlı, kullanıcı onaylı öneri, şube kapsamı ve ölçüm zorunlu. Bulut sağlayıcısı veya otomatik aksiyon ayrı karar. | Bulut seçimi için veri aktarımı, erişim, saklama, maliyet ve kayıp ağ davranışı değerlendirilir. |

**E0 uygulama kararı.** WinForms, cihaz ve kabul bilgilerini [kayıt komutuyla](../src/RepairTwin.Application/RegisterServiceRequest.cs) [uygulama servisine](../src/RepairTwin.Application/ServiceIntake.cs) verir. Komut sonucu takip numarasıdır. Form listeyi ve ayrıntıyı mevcut okuma yolundan açar. Servis akışları `RepairTwin.Application` içindeki saklama arayüzünü kullanır. Alan kuralları Core’da, EF eşlemeleri ve SQLite uygulaması Data’da kalır. Mevcut kayıt biçimi, SQLite şeması ve migration zinciri korunur. Akademik rapor nihai akademik kapsamda tek seferde güncellenir.

**E1 servis kabulü denemesi.** Yerel ASP.NET Core sunucusu `127.0.0.1` üzerinde dinler ve varsayılan profilde var olan migration’ları oturuma özel SQLite veritabanına uygular. SQLite API profili ve masaüstü, kabul komutu ve takip sorgusu için `ServiceIntake` servisini paylaşır. [Demo sunucusu](../src/RepairTwin.Api/ServiceIntakeDemo.cs) · [API uç noktaları](../src/RepairTwin.Api/ServiceIntakeEndpoints.cs)

**E1 şirket ve şube yetkisi.** ASP.NET Core, oturuma özel anahtardan personeli belirler ve yetki politikası istek adresindeki şirket ve şube için üyeliği sorgular. SQLite Demo profili, şube kapsamını açılışta atanan cihaz üzerinden uygular. Ortak saklama katmanının kapsam parametresi olmadan çağrıldığı masaüstü yolu ve SQLite şeması korunur. [Yetki politikası](../src/RepairTwin.Api/DemoBranchAccess.cs) · [SQLite sorguları](../src/RepairTwin.Data/SqliteServiceRequestStore.cs)

**E1 kalıcı PostgreSQL profili.** Sürümlü SQL, yerel sentetik veritabanında şirketi, şubeyi, personeli, üyeliği, cihazı ve servis kaydını oluşturur. Bileşik yabancı anahtarlar, servis kaydındaki cihazın ve kabulü yapan personelin aynı şirket ve şubeye bağlı olmasını zorunlu kılar. Aktif üyelik, hem API yetki kontrolünde hem de kayıt okuma ve yazma sorgularında aranır. Üyelik pasife alındığında tarihsel kabul sahipliği saklanır. PostgreSQL bağdaştırıcısı, alan doğrulaması ve takip numarası için ortak `ServiceRequest` modelini, atomik yetki ve yazma için parametreli Npgsql sorgularını kullanır. Okuma, kabul zamanı üzerinden ilk `Received` olayını verir. Bu profilde sonraki iş emri ve onarım durumları E1 kabul kapsamının devamında ele alınır. [Şema](../src/RepairTwin.Api/PostgreSql/001_branch_intake.sql) · [PostgreSQL bağdaştırıcısı](../src/RepairTwin.Api/PostgreSql/PostgreSqlDemoBranchIntake.cs) · [İki şubeli HTTP testi](../tests/RepairTwin.Tests/ServiceIntakeApiTests.cs#L93)

**E1 kabul denetimi.** PostgreSQL bağdaştırıcısı servis kabulünü ve denetim satırını aynı bağlantıda, tek transaction içinde yazar. API takip numarasını commit tamamlanınca döndürür. Bileşik FK, denetim satırının kabuldeki şirket, şube ve personeli taşımasını sağlar. `GET` isteği mevcut şirket ve şube politikasını kullanır. PostgreSQL sorgusu da personelin üyeliğini ve kayıt kapsamını denetler. Sürüm 2, önceki kabulleri koruyarak denetim tablosunu ekler. Yeni denetim satırları sürüm 2 ile açılan kabullerden oluşur. [Denetim migration’ı](../src/RepairTwin.Api/PostgreSql/002_acceptance_audit.sql) · [Atomiklik ve yetki testleri](../tests/RepairTwin.Tests/PostgreSqlAcceptanceAuditTests.cs)

**E1 kalıcı rol izinleri.** PostgreSQL şema sürümü 3, rolleri ve izinlerini ayrı tablolarda tutar. Rol ataması, FK ile personelin şirket ve şube üyeliğine bağlanır. `intake_operator` rolü `intake.create`, `acceptance_auditor` rolü `intake.audit.read` iznini taşır. Yetki politikası ve ilgili PostgreSQL sorgusu aynı SQL işlevinden aktif üyelik ve izin sonucunu alır. Rol değişikliği, açık oturumun sonraki isteğinde uygulanır. Normal takip sorgusu aktif şube üyeliği ile çalışır. SQLite profili aynı üyelik politikasını kullanmaya devam eder. [Rol migration’ı](../src/RepairTwin.Api/PostgreSql/003_branch_roles.sql) · [Rol ve şube testleri](../tests/RepairTwin.Tests/PostgreSqlAcceptanceAuditTests.cs)

**E1 sentetik kabul aktarımı.** Prova testleri, yalnızca ilk kabul durumu ve ilk tarihçesi bulunan kayıtları salt okunur SQLite kaynağından alır. Kaynak cihaz kimliğine göre hedef şirket, şube ve cihaz açıkça eşlenir. Kaynak kabul kimliği PostgreSQL identity sütununa taşınır ve sonraki numara aynı transaction içinde ayarlanır. UTC zamanlar mikrosaniyeye indirilir ve etkilenen kayıtlar sayılır. Kaynak personeli bilinmediğinden hedef satırı pasif teknik aktarım hesabına bağlanır. Denetim geçmişi yeni API kabulleriyle başlar. Boş hedef kontrolü, FK doğrulaması ve alan uzlaştırması commit öncesinde yapılır. [Prova kodu](../tests/RepairTwin.Tests/IntakeTransferRehearsal.cs) · [PostgreSQL identity aktarımı](https://www.postgresql.org/docs/18/sql-insert.html)

**E1 PostgreSQL yedekten geri yükleme.** Ayrı sentetik veritabanına `pg_dump` özel biçimi ve `pg_restore --single-transaction --exit-on-error` ile `repairtwin_e1` şeması yüklenir. Uygulama rolleri, şube üyelikleri, şema sürümleri, kabuller ve denetim satırları hedef API başlamadan alan bazında karşılaştırılır. Rol değişikliği, pasif üyelik, şube sınırı ve denetim FK'si korunur. Başarılı geri yüklemeden sonra hedef, doğru sıradaki takip numarasını ve yeni kabulün denetimini üretir. [Geri yükleme testi](../tests/RepairTwin.Tests/PostgreSqlBackupRestoreTests.cs) · [PostgreSQL yedek ve geri yükleme](https://www.postgresql.org/docs/18/backup-dump.html)

**E1 yinelenen kabul istekleri.** PostgreSQL profili isteğe bağlı `Idempotency-Key` başlığını şirket, şube ve personel kapsamında saklar. İstek alanlarının SHA-256 özeti aynı anahtarın aynı kabulü temsil edip etmediğini belirler. Kapsam ve anahtardan türetilen PostgreSQL işlem kilidi eşzamanlı kabulü sıraya alır. `Read Committed` ile kilit açıldıktan sonraki sorgu önceki işlemin kaydını görür. Kabul, denetim ve anahtar tek işlemde commit edilir. Başarılı tekrar aynı takip numarasını döndürür. Farklı veri `409` verir ve tekrar isteğinde de güncel rol yetkisi aranır. [Şema](../src/RepairTwin.Api/PostgreSql/004_intake_idempotency.sql) · [PostgreSQL işlem kilitleri](https://www.postgresql.org/docs/18/explicit-locking.html)

**E1 ilk durum geçişi.** PostgreSQL `GET` yanıtı kayıt kimliğini ve sürümü taşıyan güçlü `ETag` verir. Aynı adrese `PATCH` ile `UnderInspection` istendiğinde `If-Match` zorunludur. Eski veya başka kayda ait etiket `412` alır. Sürüm, mevcut durum, zaman ve şube izni PostgreSQL yazımında birlikte denetlenir. Sürüm artışı ile incelemeyi başlatan personel ve zaman tek işlemde saklanır. Kaybeden istek yeni sorguda kazananın sürümünü görür. SQLite akışı mevcut durum makinesini kullanır. [Migration](../src/RepairTwin.Api/PostgreSql/005_inspection_version.sql) · [HTTP If-Match](https://www.rfc-editor.org/rfc/rfc9110.html#name-if-match)

**E1 depo kapsamı.** Depo kimliği şirket, şube ve yerel depo numarasından oluşur. Yabancı anahtar, depoyu aynı şirkete bağlı şubeyle eşler. Depo kodu, şube içinde benzersizdir. Sentetik migration mevcut demo şubelerini kullanır. Bir demo şubesi kaldırılmışsa kalan kabul verisi korunarak yükseltme yapılır. [Depo migration’ı](../src/RepairTwin.Api/PostgreSql/006_branch_warehouses.sql) · [Depo ve yükseltme testleri](../tests/RepairTwin.Tests/PostgreSqlWarehouseScopeTests.cs)

**E2 yerel PDF fişleri.** SQLite okuma modeli, seçili kabulün müşteri, cihaz ve durum geçmişini tek sorguda çözer. Teslimde kalite yalnızca son onarım olayına bağlı kayıtlar arasından seçilir. DevExpress çizicisi okuma modelini A4 PDF’ye aktarır ve her alan etiketini ilk satırıyla birlikte sayfalar. WinForms tamamlanan dosyayı kullanıcının seçtiği yola taşır. [Fiş sorgusu](../src/RepairTwin.Data/ServiceReceiptWorkspace.cs) · [PDF çizicisi](../src/RepairTwin.Desktop/ServiceReceiptPdf.cs)

**E2 yerel kapanış işlemi.** Kayıt detayı son durum olayının kimliğini gönderir. Uygulama servisi güncel olayı SQLite yazma işlemi içinde okur. Core geçişi ve gerekçeyi doğrular. Aynı işlem kapanış olayını ve her açık rezervasyon için çözme hareketini yazar. Çözme eldeki fiziksel stoğu ve tüketilmiş miktarı korur. Yeni kapanış alanı eski durum olaylarında boş kalır. [Uygulama servisi](../src/RepairTwin.Application/ServiceIntake.cs) · [İşlem ve yarış testleri](../tests/RepairTwin.Tests/ServiceClosureTests.cs)

**E2 merkezî masaüstü pilotu.** `--central-demo`, yerel SQLite yolu hesaplanmadan ayrı WinForms penceresi açar. Taşıma katmanındaki `CentralIntakeClient`, sabit 127.0.0.1 adresi ve oturum kapsamıyla çalışır. Proxy ve yönlendirme kapalıdır. Oturum anahtarı bellektedir. `GET` ile alınan güçlü `ETag`, aynı kaydın `PATCH` isteğinde `If-Match` olarak gönderilir. Sunucu işlem yetkisini ve sürümü denetler. Kayıt değişmişse arayüz eski kopyayı boşaltır. Üretim kimliği ve TLS, cihazlar arası pilot için ayrı kabul kalemleridir. [İstemci](../src/RepairTwin.ApiClient/CentralIntakeClient.cs) · [HTTP testleri](../tests/RepairTwin.Tests/CentralIntakeClientTests.cs)

**E2 kesin tekrar sözleşmesi.** PostgreSQL profili `POST /service-requests/idempotent` yolunda yetki ve işlem anahtarını zorunlu tutar. Yeni yol ve mevcut kabul yolu aynı kapsama bağlı PostgreSQL defterini çağırır. SQLite profilinde bu yazma yolu tanımlı değildir. Böylece aynı masaüstü isteği SQLite profiline ulaşırsa yazma gerçekleşmeden reddedilir. [API](../src/RepairTwin.Api/ServiceIntakeEndpoints.cs) · [Birlikte çalışma testleri](../tests/RepairTwin.Tests/PostgreSqlIntakeIdempotencyTests.cs)

**E2 merkezî iş kuyruğu.** PostgreSQL, `intake.queue.read` iznini API politikasında ve liste sorgusunun içinde denetler. Liste tarihi ve kayıt kimliği azalan bileşik dizinle sayfalanır. İmleç son satırın tarih ve kimliğidir. Listeye yeni bir kayıt eklenirse sonraki sayfa önceki satırları tekrarlamaz. Durum gerçek inceleme olayından okunur. Kuyrukta takip numarası, cihaz numarası, kabul tarihi ve durum görünür. [Veri sorgusu](../src/RepairTwin.Api/PostgreSql/PostgreSqlIntakeQueue.cs) · [Kuyruk testleri](../tests/RepairTwin.Tests/CentralQueueTests.cs)

**E2 kabul sonucu sorgulama.** Belirsiz yanıtta masaüstü işlem anahtarını kopyalanabilir referans olarak gösterir. Yeni oturumun `GET /service-requests/acceptance-outcome` isteği referansı `Idempotency-Key` başlığında taşır. API ve SQL şirket, şube, personel ve güncel kabul yetkisini tekrar doğrular. Defterdeki eşleşme yalnız takip numarasını döndürür ve HTTP yanıtı önbelleğe alınmaz. Eşleşme yoksa sorgu hiçbir kayıt oluşturmadan `404` döndürür. [Kabul API’si](../src/RepairTwin.Api/ServiceIntakeEndpoints.cs) · [Kurtarma testleri](../tests/RepairTwin.Tests/CentralAcceptanceClientTests.cs)

**E2 merkezî teknisyen kapsamı.** Bileşik şirket, şube ve personel ilişkisi atanabilir teknisyenleri üyeliğe bağlar. `work_order.plan` izni aday listesini okur. Sorgu aynı şubedeki aktif üyeleri döndürür. Üyelik kapatıldığında teknisyen listeden çıkar ve önceki kimliği saklanır. [Migration](../src/RepairTwin.Api/PostgreSql/008_workshop_technicians.sql) · [Kapsam testleri](../tests/RepairTwin.Tests/PostgreSqlWorkshopTechnicianTests.cs)

**E2 sürümlü iş emri ataması.** İlk `PUT /work-order` isteği `If-None-Match: *` ile, düzenleme `If-Match` ile yapılır. PostgreSQL kabul satırını kilitleyip güncel iş emri sürümünü okur. Adayın aktif üyeliği denetlenir. Teknisyen, atama anındaki ad, öncelik ve sürüm ilişkili denetim olayıyla aynı işlemde yazılır. Kabul sürümü ile atama sürümü bağımsızdır. [Migration](../src/RepairTwin.Api/PostgreSql/009_work_order_assignment.sql) · [Yarış ve geri alma testleri](../tests/RepairTwin.Tests/PostgreSqlWorkOrderPlanTests.cs)

**E2 atama geçmişi.** `work_order.history.read` izni atama yapma yetkisinden bağımsızdır. PostgreSQL olayları şirket, şube, kabul ve güncel izinle sınırlar. Sayfalama azalan sürümle yapılır. Geçmiş ekranı atama anındaki teknisyen adı, öncelik, personel kimliği ve olay zamanını gösterir. [Yetki migration’ı](../src/RepairTwin.Api/PostgreSql/010_work_order_history_access.sql) · [Yetki ve geçmiş testleri](../tests/RepairTwin.Tests/PostgreSqlWorkOrderPlanTests.cs)

**E2 kişisel teknisyen kuyruğu.** `repair_technician` rolündeki `work_order.assigned.read`, yalnız güncel iş emri ataması oturumun personel kimliğine bağlı kayıtları listeler. Şirket, şube ve aktif üyelik sorguda doğrulanır. Öncelik güncel iş emrinden gelir. Genel şube kuyruğu ayrı izinle açılır. [Yetki ve dizin migration’ı](../src/RepairTwin.Api/PostgreSql/011_assigned_work_queue.sql) · [Yeniden atama testleri](../tests/RepairTwin.Tests/CentralQueueTests.cs)

**E2 onarım tamamlama.** Aynı servis kaydının sürümlü `PATCH` isteği `Repaired` durumu ve onarım notu taşır. `intake.repair.complete` izni, aktif üyelik, güncel atama ve önceki inceleme doğrulanır. Onarım olayı mevcut iş emri sürümüne bağlanır. Onarım notu ve yeni servis sürümü aynı işlem içinde saklanır. [Migration](../src/RepairTwin.Api/PostgreSql/012_service_repair_completion.sql) · [Yetki, yarış ve geri alma testleri](../tests/RepairTwin.Tests/PostgreSqlServiceRepairTests.cs)

**E2 merkezî kalite kontrolü.** Okuma ve yazma ayrı izinlerdir. Core, üç temel testin tamamını ve başarısız kontroldeki bulguyu doğrular. Bir onarım sürümü için tek karar yazılır. Onarımı yapan personel kendi kalite kararını giremez. PostgreSQL sonuç, üç test satırı, denetçi ve zamanı aynı işlemde saklar. [Migration](../src/RepairTwin.Api/PostgreSql/013_service_quality_check.sql) · [Kalite testleri](../tests/RepairTwin.Tests/PostgreSqlServiceQualityTests.cs)

**E2 kalite onaylı merkezî teslim.** `intake.deliver` izniyle gönderilen sürümlü `PATCH`, son onarımın başarılı kalite kararını gerektirir. PostgreSQL yabancı anahtarı teslimi aynı onarımın `passed=true` sonucuna bağlar. Yeni servis sürümü ve teslim eden personel ile teslim zamanı aynı işlemde kaydedilir. Teslim aynı takip numarasının durum geçmişine eklenir. [Migration](../src/RepairTwin.Api/PostgreSql/014_quality_gated_delivery.sql) · [Teslim testleri](../tests/RepairTwin.Tests/PostgreSqlServiceDeliveryTests.cs)

**E2 merkezî yeniden onarım.** `intake.rework` izniyle gönderilen sürümlü `PATCH`, son onarımın başarısız kalite kararına bağlı tek bir atölyeye dönüş yazar. PostgreSQL servis sürümü, dönüş olayı, personel ve zamanı aynı işlemde kaydeder. Güncel atölye dönüşü yeni iş emri düzenlemesine ve atanan teknisyenin yeni onarımı kaydetmesine izin verir. Önceki not ve karar silinmez. Teslim yeni onarımın başarılı kontrolüne bağlanır. [Migration](../src/RepairTwin.Api/PostgreSql/015_quality_gated_rework.sql) · [API testleri](../tests/RepairTwin.Tests/PostgreSqlReworkTests.cs)

**E2 merkezî kalite geçmişi.** `GET /quality/history`, `intake.quality.read` izniyle aynı takip numarasındaki kayıtlı kararları onarım sürümüne göre sayfalar. PostgreSQL, sayfayı karar satırlarından seçer ve her kararın tüm testlerini sonradan birleştirir. Canlı izin denetimi, şirket ve şube kapsamı sorgunun parçasıdır. Masaüstü geçmiş penceresinde kayıt anındaki test etiketleri gösterilir. [API](../src/RepairTwin.Api/ServiceQualityEndpoints.cs) · [Masaüstü](../src/RepairTwin.Desktop/CentralQualityHistoryForm.cs)

**E2 merkezî depo stoku.** Şirket kataloğu ile şube ve depo bakiyeleri ayrı tablolardır. Bileşik yabancı anahtarlar şirketler arası parça ve depo eşlemelerini engeller. `inventory.read` izniyle yapılan stok sorguları yalnızca seçili şubeyi ve depoyu kapsar. Fiziksel, ayrılan ve kullanılabilir adet ayrı gösterilir. İkmal eşiği depo ve parça için isteğe bağlıdır. İlk pilot yazma kapsamı iş emrine bağlı rezervasyon ve hareket işlemiyle ilerler. [Migration](../src/RepairTwin.Api/PostgreSql/016_warehouse_inventory.sql) · [API](../src/RepairTwin.Api/WarehouseInventoryEndpoints.cs)

**E2 merkezî iş emri stok hareketleri.** `inventory.allocate` yazma yetkisini, güçlü `If-Match` etiketi servis sürümünü denetler. Hareket kimliği iş emri kapsamında kaydedilir ve aynı personelin aynı içerikli isteği ikinci kez stok düşürmez. PostgreSQL önce servis kaydını kilitler. Depo bakiyesi, işe ayrılan veya kullanılan adet ve hareket aynı işlemde yazılır. Kullanılabilir stok yetersizse veya onarım açık rezervasyonları varken tamamlanmak istenirse sunucu çakışma döndürür. [Migration](../src/RepairTwin.Api/PostgreSql/017_work_order_part_movements.sql) · [Yarış ve geri alma testleri](../tests/RepairTwin.Tests/PostgreSqlWorkOrderPartMovementTests.cs)

**E2 iş emri parça ekranı.** Okuma modeli depo miktarını ve iş emrinin kendi tahsisini tek sorgudan getirir. WinForms, sayfadaki servis sürümünü harekete bağlar. Belirsiz yanıtta geçici taslağı dondurur ve aynı kimlik, sürüm, parça ve adetle açık tekrar sunar. [Okuma modeli](../src/RepairTwin.Api/PostgreSql/PostgreSqlWorkOrderStock.cs) · [Ekran](../src/RepairTwin.Desktop/CentralWarehouseStockForm.cs)

**E2 gerekçeli merkezî kapanış.** `intake.close` ve güçlü `If-Match` ile iptal veya onarılamaz sonucu Core durum kuralına göre yazılır. PostgreSQL servis kaydını, ardından ilgili stok satırlarını depo ve parça sırasıyla kilitler. Sürüm, gerekçe, çözüm ve her parça hareketi aynı işlemde kaydedilir. Önceki tüketim ve ayrı iş emirlerinin rezervasyonları korunur. [Migration](../src/RepairTwin.Api/PostgreSql/018_service_closures.sql) · [Kapanış testleri](../tests/RepairTwin.Tests/PostgreSqlServiceClosureTests.cs)

**E2 merkezî teklif ve müşteri kararı.** Okuma, teklif verme ve karar kaydetme ayrı izinlerdir. PostgreSQL başlık ve kalemleri birlikte yazar, karar sürüme ayrı ve tekil olarak bağlanır. Core kalem sınırları ve karar notu ortak doğrulanır. Son teklifin karar durumu, aynı servis kilidi altında parça kullanımı ve onarımda kontrol edilir. Teklifsiz işler mevcut akışı sürdürebilir. [Migration](../src/RepairTwin.Api/PostgreSql/019_work_order_quotes.sql) · [API testleri](../tests/RepairTwin.Tests/PostgreSqlWorkOrderQuoteTests.cs)

**E2 WinForms merkezî teklif ekranı.** Mevcut kalem düzenleyicisi korunur. Teklif, gösterilen sürümden yeni taslak olarak oluşturulur ve beklenen sürümle yazılır. Taslak açıkken güncel teklif sorgulanabilir. Parça ekranı gösterilen işte onay gerekip gerekmediğini aynı sunucu okumasından alır. [Teklif ekranı](../src/RepairTwin.Desktop/CentralQuoteForm.cs) · [Parça okuma modeli](../src/RepairTwin.Api/PostgreSql/PostgreSqlWorkOrderStock.cs)
