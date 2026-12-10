# Dönem projesi föyü — Gereksinim ve kanıt eşlemesi

**Kaynak** `Donem_Projesi_Foyu.pdf`, öğrencinin İndirilenler klasöründeki asıl belge. PDF’nin beş fiziksel sayfası 9 Aralık 2026’da metin ve görüntü üzerinden incelendi. Aşağıdaki sayfa numaraları PDF görüntüleyicisinin fiziksel sırasını kullanır. Kimlikler RepairTwin AI takip numaralarıdır.

Föy maddeleri doğrulandı. Sağ sütun akademik teslimde beklenen kanıtı gösterir. Mevcut ilk geliştirme kanıtları tablonun altında yer alır.

| Kimlik | Föydeki beklenti | Kaynak | RepairTwin AI kabul kanıtı |
| --- | --- | --- | --- |
| NTP-01 | Bireysel geliştirme. Aynı konu sınıfta en fazla üç öğrenci tarafından seçilebilir. | §1, §4, §8, s. 1, 3–4 | Konu uygunluğunun sınıf listesi veya öğretim elemanı üzerinden teyidi. Bireysel katkıyı gösteren gerçek Git geçmişi. |
| NTP-02 | Visual Studio 2026 ve C#. Windows Forms masaüstü uygulaması. | Özet ve §2.1, s. 1 | Uyumlu araç sürümleriyle Visual Studio 2026’da açılan, derlenen ve çalışan çözüm. Kurulum bilgisinin README’de bulunması. |
| NTP-03 | Düzenli ve kullanışlı bir arayüzde DevExpress bileşenleri. | §2.2, §5, s. 1–3 | Servis listesinde DevExpress `GridControl` ve veri girişinde uygun DevExpress kontrolleri. Çalışan ekran ve ekran görüntüleri. Geliştirme ve demo için paket, Designer ve lisans uygunluğu. |
| NTP-04 | Access dışında bir veritabanı. Birden fazla ilişkili tablo ve kalıcı ekleme, listeleme, güncelleme, silme. EF Core öneriliyor, ADO.NET alternatif. | §2.3, §5, s. 2–3 | Müşteri, cihaz ve servis kabulü arasındaki ilişkileri gösteren ER şeması. CRUD ve yeniden açılış senaryoları. Bağlı kaydı silme girişiminde veri bütünlüğünün ve anlaşılır hata mesajının doğrulanması. |
| NTP-05 | Girdi doğrulama ve anlamlı hata/uyarı mesajları. | §3, §5, s. 2–3 | Eksik alan ve geçersiz durum değişikliğinin kaydı değiştirmemesi. Beklenen veri erişimi hatasının arayüzde anlaşılır biçimde gösterilmesi. |
| NTP-06 | Ders kapsamındaki OOP kavramlarının çoğunun görünür kullanımı. Arayüz, iş mantığı ve veri erişimi ayrımı tavsiye ediliyor. | §3, s. 2–3 | Sınıf ve nesneler, kapsüllenmiş durum kuralları, koleksiyonlar, generic yapılar, arayüz veya soyut sınıf, uygun yerde çok biçimlilik veya kalıtım ve istisna yönetimi için kod örnekleri. Rapor ve demoda örneklerin gerekçesi. |
| NTP-07 | AI desteği. Föy, bulut API’si, yerel model, ML.NET ve DevExpress AI bileşenlerini örnekliyor. | Özet, §2.5, §5, §6.3, §7, s. 1–4 | Servis kaydının ayıklanmış metninden gerçekten oluşan özetin arayüzde gösterilmesi. Sağlayıcıya ulaşılamadığında servis işlemlerini sürdürebilen ekran. Rapor ve demoda kullanılan yaklaşım. |
| NTP-08 | GitHub reposu, süreç boyunca anlamlı commit’ler, çalışan kaynak ve tanıtım, teknoloji, kurulum ve çalıştırma bilgilerini içeren README. Repo herkese açık veya hocaya erişim verilmiş olmalı. | §2.4, §6.1, §8, s. 2–4 | Hoca erişimi kontrolü, gerçek commit geçmişi, temiz klondan kurulum ve çalıştırma provası, tamamlanmış README. |
| NTP-09 | API anahtarları, bağlantı dizeleri ve parolalar depoya yüklenmez. | §2.4, §8, s. 2, 5 | Örnek ayarlar ve gizli değerler için yerel yapılandırma. Paylaşım öncesi takip edilen dosyaların ve commit farklarının kontrolü. |
| NTP-10 | Yazılı raporda sekiz içerik başlığı. AI yardımı kullanıldıysa belirtilir. | §6.2, §8, s. 4 | Kapak ve öğrenci bilgileri, özet/amaç, teknolojiler, tablolar ve ilişkiler/ER şeması, sınıflar ve mimari/UML veya sınıf açıklaması ile OOP örnekleri, ekran görüntüleri, zorluklar ve çözümler, sonuç/repo bağlantısı/kaynaklar. Kodlamadaki AI desteği ve uygulamadaki AI özelliği ayrıca açıklanır. |
| NTP-11 | Canlı demo ve kısa teknik anlatım. | §6.3, s. 4 | Temel CRUD ve servis akışı, AI sonucu, mimari, veritabanı ilişkileri ve OOP kararlarının sentetik verilerle gösterimi. |
| NTP-12 | Basit raporlama veya dışa aktarma isteğe bağlı. Student Developer Pack öneri. | §2.4, §5, s. 2–3 | Akademik sürüm yetiştiğinde rapor veya dışa aktarma ayrı bir özellik olarak değerlendirilebilir. |

## İlk geliştirmeden gelen kanıtlar

| Föy maddesi | Kod ve belge | Teslim için kalan |
| --- | --- | --- |
| NTP-02 ve NTP-03 | [C# WinForms ve DevExpress ekranı](../src/RepairTwin.Desktop/IntakeForm.Layout.cs) Windows’ta .NET 10 ve DevExpress 25.2.12 ile çalıştırıldı. | Visual Studio 2026 ve lisanslı veya geçerli deneme anahtarlı teslim ortamında Designer ve canlı demo provası. |
| NTP-04 | [İlk migration](../src/RepairTwin.Data/Migrations/20261209152941_InitialServiceIntake.cs), [veri ilişkileri](DESIGN.md#veri-modeli) ve [cihaz CRUD testleri](../tests/RepairTwin.Tests/ServiceIntakeTests.cs). | Teslim provasında aynı CRUD adımlarını masaüstünden göster. |
| NTP-05 | [Girdi ve durum kontrolleri](../src/RepairTwin.Core/ServiceRequest.cs), [onarım ve teslim testleri](../tests/RepairTwin.Tests/ServiceIntakeTests.cs) ve [DevExpress hata mesajları](../src/RepairTwin.Desktop/IntakeForm.cs). | Teslim provasında geçersiz bağımlı cihaz silme ve eksik onarım notunu göster. |
| NTP-06 | [C# servis akışı](../src/RepairTwin.Core/ServiceIntake.cs), [saklama arayüzü](../src/RepairTwin.Core/IServiceRequestStore.cs) ve [OOP eşlemesi](DESIGN.md#oop-ve-ders-anlatımı) | Örneklerin raporda ve canlı demoda anlatılması. |
| NTP-07 | [Ollama özeti](../src/RepairTwin.Data/OllamaServiceSummary.cs) ve [sağlayıcı testleri](../tests/RepairTwin.Tests/OllamaServiceSummaryTests.cs). Yerel Gemma modeli ile sentetik not özetlendi. | Temiz teslim ortamında modelin hazır olması ve AI demo provası. |
| NTP-04 ve NTP-06 | [İş emri modeli](../src/RepairTwin.Core/WorkOrder.cs) ve [atölye işlemleri](../src/RepairTwin.Data/WorkshopWorkspace.cs). Servis kaydı, teknisyen ve iş emri tablo ilişkileriyle kurulur. İş emri önceki değişiklikleri koruyan sürüm denetimi kullanır. | Raporun sınıf, ilişki ve ekran bölümlerine yeni atölye kanıtlarını ekle. |
| NTP-04, NTP-05 ve NTP-06 | [Teklif ve kalem modeli](../src/RepairTwin.Core/ServiceQuote.cs). Teklif ve kalemler ilişkili tablolarda saklanır. Tutar kalemlerden hesaplanır. Karar alınan sürümün değişmezliği ve onarım onayı [SQLite testlerinde](../tests/RepairTwin.Tests/ServiceIntakeTests.cs) doğrulandı. | Teslim raporunda teklif ilişkilerini, kapsüllemeyi ve örnek ekranı göster. |
| NTP-03, NTP-04, NTP-05 ve NTP-06 | [DevExpress stok ekranı](../src/RepairTwin.Desktop/InventoryForm.cs), [stok modeli](../src/RepairTwin.Core/StockPart.cs) ve [kalite kontrol modeli](../src/RepairTwin.Core/QualityCheck.cs). İş emri, parça, stok hareketi ve kalite kontrolü ilişkileri SQLite şemasına eklendi. | Yetersiz stok ve başarısız kalite kontrolü [genişletilmiş canlı demoda](teslim/CANLI_DEMO.md#stok-ve-kalite-kontrol-gösterimi) göster. |
| NTP-04, NTP-05, NTP-06 ve NTP-12 | [Garanti modeli](../src/RepairTwin.Core/ServiceWarranty.cs) aynı cihaz ve teslim tarihini doğrular. [Atölye raporu](../src/RepairTwin.Data/WorkshopReports.cs) süreyi durum geçmişinden hesaplar ve tekrar kabulünü önceki onarım numarasına bağlar. | Garanti kapsamı ve model bazında tekrar örneğini sentetik verilerle göster. |
| NTP-07 ve NTP-12 | [Tekrar incelemesi](../src/RepairTwin.Data/OllamaServiceSummary.cs) iki kaynak kaydın teknik alanlarını yerel modelle karşılaştırır. [Test](../tests/RepairTwin.Tests/OllamaServiceSummaryTests.cs) kaynak numaralarını ve gönderilen metin sınırını doğrular. | Rapor ekranında kaynak kayıtları ve modelin önerdiği doğrulama adımlarını göster. |
| NTP-03, NTP-04, NTP-05 ve NTP-06 | [Kontrol listesi](../src/RepairTwin.Core/QualityChecklist.cs) arıza kategorisinden türetilir. [Servis kaydı](../src/RepairTwin.Core/ServiceRequest.cs) atölyeye dönüşü doğrular ve her onarımın notunu tarihçede saklar. | Başarısız bir adımı, ikinci onarımı ve geçmişteki iki kontrolü göster. |
| NTP-03, NTP-04, NTP-05 ve NTP-06 | [Kabul bilgileri](../src/RepairTwin.Core/IntakeCondition.cs) servis kaydıyla birlikte yazılır. Görünür hasar açıklaması doğrulanır ve kabul bilgisi başka bir kayda taşınmaz. | Görünür hasar için eksik açıklamanın reddini ve kayıt detayında saklanan aksesuarı göster. |
| NTP-08 ve NTP-09 | Yerel Git başlangıcı, [README](../README.md) ve [yerel dosya dışlama kuralları](../.gitignore) | Erişilebilir GitHub deposu, anlamlı commit geçmişi ve temiz klondan kurulum. |
| NTP-10 | Yerel teslim klasöründeki beş sayfalık Word raporu ve uygulamadan iki gerçek ekran görüntüsü. | Kapaktaki öğrenci numarası ve gerçek GitHub bağlantısı. |
| NTP-11 | [Canlı demo akışı](teslim/CANLI_DEMO.md), sentetik veriyle teslim ve AI ekranı. | Teslim bilgisayarında kesintisiz 5–6 dakikalık canlı prova. |

## Yapay zekâ maddesinin yorumu

§2.5 yapay zekâ desteğini zorunlu kılıyor. §5 bunu opsiyonel bonus olarak listeliyor, §6.3 ise demo maddesini özelliğin varlığına bağlı yazıyor. §7 rubriği AI entegrasyonunu zorunlu olarak etiketleyip +10 puan gösteriyor. Plan, §2.5 ve §7’yi karşılamak için ilk akademik sürümde çalışan bir AI işlevi içeriyor.

## Rubrik

İşlevsellik ve tamlık 25, OOP ve kod kalitesi 20, veritabanı 15, DevExpress 10, GitHub 10, yazılı rapor 10 ve canlı demo 10 puan. Föyde toplam 100 puanın yanında AI entegrasyonu için +10 puan yer alıyor.

Geliştirme sırasında her ilgili görevde kanıt sütununa test, kod, Git değişikliği, rapor bölümü veya demo adımı bağlantısı eklenir. Güncel duruma [STATUS.md](../STATUS.md) üzerinden ulaşılır.
