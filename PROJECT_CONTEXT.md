# RepairTwin AI — Proje bağlamı

Bu bireysel Nesne Tabanlı Programlama projesi, teknik servis personelinin bir cihazı teslim alıp şikâyeti kaydetmesini, onarım durumunu takip etmesini ve cihazın önceki servis kayıtlarına ulaşmasını amaçlar. İleride biriken verilerden tekrarlayan arızaları görmek ve ürün geliştirme ekibine geri bildirim vermek mümkün olacak.

## Kurumsal ürün vizyonu

10 Aralık 2026 kullanıcı talebi, çalışan akademik sürümden çok kullanıcılı teknik servis yönetim platformuna geçişi tanımlar. WinForms ve DevExpress ana istemci teknolojileridir. Mevcut iş kuralları, testler ve akademik çalışma profili korunur. Zaman takvimi akademik teslimi yönetir. Kurumsal özellik sırası iş değeri, bağımlılık, veri ve güvenlik riski ile ticari kullanım üzerinden belirlenir.

İlk aşama kaynak ve veri denetimi ile tasarım önerisidir. Mimari, kapsam ve üretim verisini etkileyen geçişler kullanıcı kararına bağlıdır. Akademik Word raporu her modülde yenilenmez. Föy, geliştirme kanıtı ve ekranlar nihai akademik sürümde tek rapora alınır. [Denetim ve toplu onay](docs/DESIGN.md#kurumsal-dönüşüm) · [29 alanın kapsamı](docs/TRACEABILITY.md#kurumsal-gereksinim-matrisi)

## Konuşulanlar ve kaynakları

| Görüşme | Projeye etkisi |
| --- | --- |
| [Proje Fikri Geliştirme](https://chatgpt.com/c/6b095787-0af8-83ed-bf74-20e39b79df92) | Güncel yön RepairTwin AI. Kullanıcı, dönem projesi föyünün bütün maddelerinin karşılanmasını, planlama ve dokümantasyonun koddan önce yapılmasını, profesyonel Git/GitHub geçmişini ve başka bir ajanın depodan devam edebilmesini istedi. Codex’in işleri kendi planlaması ve her görev için ayrı istem beklememesi de açık talepti. |
| [C Sharp DevExpress Proje Fikirleri](https://chatgpt.com/c/6ad5c714-40dc-83eb-bb3d-fa91b2dabbbb) ve [Antigravity ile C# projesi](https://chatgpt.com/c/694007e2-4e78-832b-9f7e-8105d3373524) | Kullanıcı C#, DevExpress ve masaüstü teknik servis otomasyonu yönünü konuştu. Web ve tasarım becerilerini ileride geliştirmek de öğrenme hedefiydi. |
| [Teknik Servis Otomasyonu](https://chatgpt.com/c/6952f118-42b4-8331-8479-e2ee3b3364e8) | Daha eski SmartService örneğinde servis talebi, ürün, onarım kaydı, AI analizi ve ürün geri bildirimi konuşuldu. ASP.NET Core kod parçaları ve Antigravity istemleri sohbet taslağı olarak kaldı. Kullanılabilecek iş fikirleri servis kaydı, durum takibi ve arıza geçmişi. |

Güncel sohbet bir Development Kit çalışmasının başlatıldığını bildiriyor. Tamamlanmış paket veya araştırma raporu erişilebilen konuşmalarda ve çalışma klasöründe bulunmadı. Bu klasör için başlangıç belgeleri yerel föy ve doğrulanabilen görüşmelerden hazırlandı.

## Akademik taban

Föy, Visual Studio 2026, C# ve Windows Forms yönünü, gerçek DevExpress kontrollerini, Access dışında ilişkisel veri depolamayı, tam CRUD akışını, girdi doğrulamayı, GitHub üzerinde düzenli gelişim geçmişini, açıklayıcı README’yi, yazılı raporu ve canlı demoyu öngörüyor. Yapay zekâ desteğini açıkça zorunlu kılan bölümler bulunduğu için plan ilk akademik sürümde çalışan bir AI özelliği içeriyor. Bölüm numaraları, kabul kanıtları ve rubrik [föy eşlemesinde](docs/TRACEABILITY.md) yer alıyor.

## Önerilen ilk ürün kapsamı

- Tek servis personeli, müşteri ve cihaz kaydını oluşturur, cihazı seçip şikâyetle birlikte servis kabulü açar ve kayıt numarasını alır.
- Servis personeli DevExpress listesinde kaydı bulur ve detayını açar. İzin verilen her durum değişikliği tarihçeye eklenir.
- Akademik sürümde kalıcı CRUD, tablo ilişkileri ve anlamlı doğrulama mesajları demo edilir. Bağlı kayıtların geçmişini koruyan silme kuralı ayrıca test edilir.
- Dar AI özelliği, seçilmiş bir servis kaydının ayıklanmış şikâyet ve teknisyen notlarından incelenebilir bir özet üretir. Servis personeli sonucu ekranda görür. Servis durumunu iş kuralları ve kullanıcı işlemleri yönetir.
- İkinci ürün aşamasında onarım ve iş emri, fiyat teklifi, parça hareketi, kalite kontrol, teslim ve garanti akışları değerlendirilecek. RepairMemory, benzer vakalar, tekrarlama analizi, kârlılık ve ürün geri bildirimi için veri ihtiyacı daha sonra ölçülecek.

## İlk teknik kararlar

| Karar | Başlangıç önerisi ve doğrulama ölçütü |
| --- | --- |
| Uygulama yapısı | Tek Windows uygulaması içinde ekranları, iş kurallarını ve veri erişimini ayır. İlk senaryo üzerinden hangi ayrımın ayrıca proje olarak anlamlı olduğunu değerlendir. |
| .NET ve DevExpress | Visual Studio 2026 ile üretici desteği olan bir DevExpress ve .NET eşleşmesini dene. Paket erişimi, lisans, Designer, temiz derleme ve çalışma doğrulandıktan sonra proje sürümlerini sabitle. [DevExpress uyumluluk tablosu](https://docs.devexpress.com/WindowsForms/8092/prerequisites) |
| Veritabanı ve veri erişimi | Tek kullanıcıyla yerel demo için SQLite + EF Core ilk aday. İlişkiler, kalıcı kayıt ve migration denemesiyle doğrula. ADO.NET daha az ORM altyapısı ve daha çok elle SQL gerektirir. Çok istasyonlu kullanım somut gereksinime dönüşürse sunuculu SQL Server veya PostgreSQL seçeneklerini değerlendir. [SQLite EF Core sağlayıcısı](https://learn.microsoft.com/ef/core/providers/sqlite/) |
| Yapay zekâ | Uygulama bir AI sağlayıcısını değiştirilebilir bir sınır üzerinden çağırır. Yerel modelin donanım ve kurulum maliyetini, bulut API’sinin bağlantı, kimlik bilgisi ve veri paylaşımı gereksinimlerini karşılaştır. Tek gerçek senaryo ve kontrollü hata davranışı ile seçim yap. |

İlk kodda .NET 10, SQLite ve EF Core kullanılıyor. AI sağlayıcısı ile teslimde kullanılacak DevExpress sürümü demo ortamında doğrulanacak. Uygulanan kararlar ve OOP eşlemesi [akademik sürüm tasarımında](docs/DESIGN.md), geliştirme sırası [ROADMAP.md](ROADMAP.md), güncel doğrulama ve sıradaki adım [STATUS.md](STATUS.md) içinde tutulur.
