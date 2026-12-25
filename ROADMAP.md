# RepairTwin AI geliştirme yol haritası

Bu plan, C# ile geliştirilecek masaüstü teknik servis otomasyonunu servis kabulünden onarım verilerinin analizine doğru aşamalara böler. Akademik kapsamın kaynağı orijinal NTP dönem projesi föyüdür. Aşamaların sırası, ilk kod görevi ve ürün kabul ölçütleri çalışma önerisidir. Föy maddeleri ve doğrulama kanıtları [gereksinim izleme tablosunda](docs/TRACEABILITY.md) takip edilir.

[Kurumsal yol haritası](#kurumsal-yol-haritası), mevcut akademik sürümden güvenli çok kullanıcılı pilota geçişi planlar. K1–K6 için [toplu onay](docs/DESIGN.md#toplu-onay-paketi) kaydedildi. Akademik teslim takvimi aşağıda ayrı tutulur.

## Akademik teslim takvimi · Aralık 2026

| Hedef | Bitiş ölçütü |
| --- | --- |
| 9–10 Aralık | Cihaz CRUD işlemleri ve kabulden teslime durum akışı tamamlanır. Geçerli ve geçersiz akışlar SQLite ile sınanır. |
| 11 Aralık | Sentetik servis notuyla çalışan AI özeti ve hata senaryosu uygulamada gösterilir. Visual Studio 2026 ve DevExpress anahtarı teslim ortamında kontrol edilir. |
| 12 Aralık | Föydeki sekiz başlığa göre rapor hazırlanır. Okunabilir ekran görüntüleri ve kısa demo akışı kaydedilir. |
| 13 Aralık | GitHub depo erişimi ve temiz klondan kurulum doğrulanır. Canlı demo provası yapılır. |
| **14 Aralık** | Çalışan akademik sürüm, rapor ve demo hazır. Özellik kapsamı sabitlenir. |
| 15–16 Aralık | Yalnızca teslimi engelleyen düzeltmeler ve son kontrol. Teslim son günü 16 Aralık. |

DevExpress deneme bildirimi farklı açılışlarda 16 ve 17 Aralık tarihlerini gösterdi. Teslim ortamı kontrolünü öne al. Atölye yönetimi, ders demosuna kabulden teslime kadar tek bir bağlı senaryo olarak eklenir. Sonraki modüllerin kapsamı çalışan teslim sürümü korunduktan sonra adım adım genişletilir.

## Ürün genişletme sırası

| Sıra | Ürün yeteneği | Bitiş ölçütü |
| --- | --- | --- |
| RT-008 | Atölye yönetimi | Servis kaydına sorumlu teknisyen, öncelik, hedef onarım tarihi ve teşhis bağlanır. Ekran açık, geciken ve teslim edilmiş kayıtları ayırır. Onarım tamamlanınca iş emri korunur. |
| RT-009 | Teklif ve müşteri onayı | İş emrinden işçilik ve parça kalemleriyle teklif hazırlanır. Toplam kalemlerden hesaplanır. Onay veya ret kayda geçer. Onaylı teklif üzerinde değişiklik, yeni sürüm açmayı gerektirir. |
| RT-010 | Yedek parça ve kalite kontrol | Parça giriş, ayırma, tüketim ve iade hareketleri kayıt altına alınır. Yetersiz stok eksiye düşmez. Değişen parça ve son test sonuçları servis kaydına bağlanır. |
| RT-011 | Garanti, tekrar eden arıza ve raporlama | Aynı cihazın önceki onarımı ve garanti ilişkisi görülebilir. Model ve teşhis kategorisine göre tekrar eden arızalar ile açık iş, gecikme ve teslim süresi ölçümleri hesaplanır. |
| RT-012 | Servis verisinden ürün içgörüsü | Tekrarlayan arızalar kaynak kayıtlarıyla incelenebilir. AI, seçilen kayıtların kanıtlarına dayanan özet ve öneri üretir. Personel çıktıyı değerlendirir. |
| RT-013 | Yeniden onarım ve kontrol listesi | Başarısız kontrol teslimi durdurur. Personel cihazı atölyeye geri alır. Yeni onarım ve kontrol önceki notlara dokunmadan kaydedilir. |
| RT-014 | Cihaz kabul durumu | Fiziksel durum, hasar notu ve teslim alınan aksesuarlar ilgili kabul kaydına bağlanır. Eski kabul bilgileri kayıt detayından okunabilir. |
| RT-015 | PDF kabul ve teslim fişi | Takip numarasıyla kabul ve teslim belgeleri hazırlanır. Kabul belgesinde cihazın fiziksel durumu ve aksesuarlar, teslim belgesinde onarım, son kalite kontrolü ve varsa garanti bilgisi görünür. |

## Teknik servis yazılımlarından geliştirme adayları

Karşılaştırmada Türkiye’de sunulan servis takip ürünleri, uluslararası atölye ve saha hizmeti yazılımları, açık kaynak topluluk projesi ve ortak onarım veri standardı incelendi. Gözlemler üreticilerin yayımladığı ürün veya kullanım belgelerine dayanır. RepairTwin için önerilen kararlar son sütundadır.

| Kaynak | Belgelenen yaklaşım | RepairTwin AI’a uyarlama |
| --- | --- | --- |
| [RepairDesk](https://help.repairdesk.co/portal/en/kb/articles/how-does-the-pos-section-work) | Kabul sırasında cihaz durumu listesi, parça seçimi ve servis fişi. | Onarım öncesi fiziksel durumu ve teslim alınan aksesuarı servis kaydında sakla. |
| [Orderry](https://help.orderry.com/en/articles/9278180-how-to-create-work-orders-on-the-workflows-page) | İş emri tipine göre alanlar, sorumlu atama ve iş emrine eklenen dosyalar. | Ücretli ve garanti kapsamındaki işlerin belge alanlarını tanımla. Fotoğrafları vaka bazında ekle. |
| [Odoo Repairs](https://www.odoo.com/documentation/master/applications/inventory_and_mrp/repairs/repair_orders.html) | Onarımda eklenen, sökülen ve geri dönüşüme ayrılan parçalar ile rezervasyon. | Değiştirilen eski parçanın müşteriye iade, hurda veya tedarikçi iadesi durumunu sakla. |
| [Dynamics 365 Field Service](https://learn.microsoft.com/en-us/dynamics365/field-service/inspections) | İş emri görevine bağlanan ve zorunlu sorular içerebilen kontrol şablonları. | Arıza kategorisine göre zorunlu adımlar seç. Uygulanan adların ve sonuçların bir kopyasını geçmişte sakla. |
| [ERPNext Non Conformance](https://docs.frappe.io/erpnext/non-conformance) | Uygunsuzluk, bulgu ve düzeltici işlem ilişkisi. | Başarısız testi, atölyeye dönüşü ve takip eden onarımı aynı kayıtta izlet. |
| [RepairShopr](https://www.repairshopr.com/features) | Parça siparişi, stok, servis raporu ve müşteri portalı. | İş emrinin beklediği parçayı satın alma satırına bağla. Kısmi teslimi ve kalan miktarı ayrı izle. |
| [ADK Teknik Servis](https://adkyazilim.com/urunler/teknik-servis-takip-sistemi) | Kabulde aksesuar ve fotoğraf, QR kodlu fiş ve aşama sorgulama. | Önce kabul bilgilerini ve yerel çıktı almayı tamamla. Dış erişimi bağımsız ürün aşamasında ele al. |
| [Irensoft Servis Takip](https://servistakip.irensoft.com/) | Fiziksel durum, gelen aksesuar ve imzaya hazır kabul ve teslim formları. | Aynı servis kaydından kabul anındaki bilgiler ve teslimde doğrulanan işlemler için iki ayrı belge çıkar. |
| [Open Repair Manager](https://github.com/Open-Repair-Manager/) | Topluluk onarımlarının birden çok oturum boyunca takibi ve QR etiketleme. | Yeniden gelen cihazı ve bir işin önceki onarım oturumlarını takip numarasıyla ayır. |
| [Open Repair Data Standard](https://standard.openrepair.org/standard.html) | Cihaz, onarım sonucu ve onarımı engelleyen nedenlerin yapılandırılmış kaydı. | Onarılamayan veya iptal edilen işlere gerekçe gir. Dönem raporunda nedenleri say ve toplamın dayandığı kayıtları göster. |

**Uygulama sırası.** Cihaz kabul bilgilerini PDF kabul ve teslim fişlerinde kullan. Ardından onarılamayan ve iptal edilen işlerin açık stok rezervasyonlarını çözerek kapatılması, kritik stok ve kısmi tedarik, benzer geçmiş onarımları arama aşamaları gelir. Müşteri portalı ve bildirimler birden çok kullanıcının erişim kuralları belirlendiğinde değerlendirilir.

## Aşamalar ve bitiş ölçütleri

| Aşama | Geliştirme kapsamı | Tamamlandığını nasıl göreceğiz? |
| --- | --- | --- |
| 0 · Projeye başlangıç | Föyü ve proje konuşmalarını planla eşleştir. Visual Studio 2026, C#, WinForms ve DevExpress araç zincirini çalışan küçük bir denemeyle doğrula. | Föy maddeleri kaynak sayfalarıyla izlenebilir. İlk sürümün iş akışı ve teknoloji kararları gerekçeleriyle kaydedilir. Bir DevExpress formu seçilen ortamda derlenir ve açılır. |
| 1 · Servis kabulü | Müşteri, cihaz, ilk servis kaydı, kayıt numarasıyla arama ve durum geçmişi. | Kullanıcı, bir cihazı servise alır ve uygulamayı yeniden açtığında kaydı ve geçmişi bulur. Hatalı girişler ve geçersiz durum geçişleri kayda yansımaz. |
| 2 · Atölye akışı ve akademik çekirdek | İş emri, teşhis, onarım ve teslimin en küçük sürümü. DevExpress ekranları, ilişkili tablolar, eksiksiz CRUD, giriş doğrulaması, hata yönetimi ve föydeki nesne tabanlı programlama kavramlarının koda yansıması. | Bir kayıt, kabulden teslimata kadar örnek verilerle yürütülür. Oluşturma, okuma, güncelleme ve silme gösterilir. İlişkili aktif kayıtların silinmesi için belirlenen kural ve hatalı veri girişi de denenir. |
| 3 · Akademik AI özelliği ve teslim | Tek bir çalışır AI özelliği. İlk öneri, bir servis kaydının ayıklanmış şikâyet ve teknisyen notlarından kısa özet üretip sonucu personele göstermek. Föydeki rapor, README, erişilebilir GitHub deposu ve canlı sunum gereksinimlerini tamamla. | Yapay zekâ çıktısı uygulama içinden gösterilebilir. Sağlayıcıya erişilemeyen senaryo ele alınır. Föydeki her zorunlu madde için kod, test, belge ya da demo kanıtı bulunur ve sunum temiz bir ortamda denenir. |
| 4 · Operasyon | Önceliğe göre teknisyen atama, kalite kontrol, teklif ve onay, parça ve stok, tedarik, ödeme, garanti, kullanıcı yetkileri ve raporlar. | Pilot kapsamındaki iş kuralları gerçekçi örneklerle doğrulanır. Kapsama göre yetersiz stok, onaysız teklif ve rol dışı işlem senaryoları test edilir. |
| 5 · Ürün zekâsı | Geçmiş vakaları arama (RepairMemory), model ve arıza türüne göre tekrarları izleme (RepeatGuard) ve ürün geliştirme geri bildirimi. Kârlılık, akıllı görev dağıtımı ve simülasyon sonraki sürüm adaylarıdır. | Bilinen örnek vakalarda sonuçlar gözden geçirilir. Tekrar raporları dönem, adet ve dayandığı kayıtları gösterir. Teknik servis çalışanı bir öneriyi değerlendirip servis kaydını kendisi günceller. |

Raporlama için teşhis, onarım ve teslim sırasında toplanacak veriler, ilgili aşamaların tasarımında belirlenir. İhtiyaç duyulan roller, gerçek kullanıcıyla denemeye geçmeden önce uygulanır. Basit rapor veya dışa aktarma, föy ve teslim süresi doğrultusunda değerlendirilebilir.

## Aşama 0 · Föyü ve altyapıyı doğrulama

1. Gereksinim izleme tablosunu canlı tut. Kod oluştukça ilgili modül veya test konumunu ve sunum adımını kaydet. Föydeki nesne tabanlı programlama kavramlarını karşılayan C# örnekleri, uygulamada karar verdikleri iş kuralıyla eşleştirilir.
2. Windows masaüstü prototipiyle `.NET` SDK, Visual Studio 2026, WinForms ve DevExpress sürümünün birlikte çalışabilirliğini değerlendir. DevExpress lisansı, paket erişimi ve tasarım araçları demo ortamı için doğrulanır.
3. Föyün izin verdiği veritabanları arasından kullanım senaryosuna göre seçim yap. Tek bilgisayarda kurulum kolaylığı için SQLite, eşzamanlı çok kullanıcılı çalışma öncelikliyse bir sunucu veritabanı değerlendirilir. Föyün önerdiği EF Core ve şema değişikliklerinin yönetimi seçimle birlikte sınanır.
4. Servis kabulünün sınırlarını yaz. İlk ekranda zorunlu alanlar, cihazın nasıl ayırt edileceği ve izin verilen durum geçişleri kararlaştırılır. Föyün istediği tam CRUD için bağımsız örnek kaydın fiziksel silinmesi ve geçmişi olan kaydın korunması, ayrı kullanıcı senaryoları olarak değerlendirilir.
5. Akademik AI özelliğinin girdi, çıktı, veri kaynağı ve kabul ölçütünü tanımla. Sağlayıcı seçeneğini erken aşamada sentetik verilerle dene. Föyün §2.5 maddesi ile sonradan gelen bonus ifadesi arasında yorum farkı bulunduğu için planda çalışan bir AI özelliği bulunur.

Araç zinciri doğrulaması ve ilk servis kabulünün iş kuralları bağımsız ilerleyebilir. Görsel kabul için Visual Studio 2026, uyumlu DevExpress ve çalışan masaüstü demosu gerekir. Veri modeli, teknik kararlar ve OOP kanıtları [akademik sürüm tasarımında](docs/DESIGN.md) kayıtlı.

## Aşama 1 · İlk kod görevi ve demo

İlk çalışma, servis kabul ekranından veritabanına ve kayıt detayına kadar tek senaryoyu tamamlar. Tam CRUD ve atölyenin geri kalan adımları akademik çekirdek aşamasına eklenir.

| Görev | Çıktı |
| --- | --- |
| RT-001 | Visual Studio 2026, .NET ve DevExpress uyumu. Temiz ortamda açılan ve çalışan DevExpress formu. |
| RT-002 | Servis kabulünün C# iş kuralları, SQLite şeması, takip numarası, durum geçmişi ve otomatik kontrolleri. |
| RT-003 | Mevcut C# akışını DevExpress listesi ve servis kabul formuna bağla. Bir cihaz seçip kayıt açmayı, yeniden bulmayı, durum değiştirmeyi ve hata geri bildirimini Windows’ta göster. |
| RT-004 | Masaüstünde cihaz bilgilerini düzenleme ve bağlantısız cihazı silme. Servis geçmişine bağlı cihazın korunmasını kullanıcı mesajı ve veri testiyle göster. |
| RT-005 | İncelenen kaydı onarım notuyla tamamla ve teslimi onayla. Önceki veritabanını yükselt ve geçmişi koruyan dört durumu göster. |
| RT-006 | Sentetik servis açıklaması ve onarım notundan AI özeti üret. Model çalışmadığında servis işlemleri sürsün. |

1. Temel servis kabul senaryosunu modelle. Müşteri ve cihaz kaydı oluştur veya mevcut kaydı seç. Cihaza bağlı servis kaydında arıza açıklamasını ve kabul zamanını sakla.
2. Servis kaydı için benzersiz bir takip numarası üret. Durumu `Alındı` olarak başlat. İlk durum ve takip numarası kayıtla birlikte saklansın.
3. Takip numarasıyla kaydı bul. Detayda cihazı, arıza açıklamasını, güncel durumu ve durum geçmişini göster.
4. Önerilen ilk geçişi `Alındı → İnceleniyor` olarak uygula. İş kuralı geçişi doğrulasın. Yeni durum ve zaman damgalı geçmiş kaydı aynı veri işlemiyle kaydedilsin.

**Kabul senaryosu**

- Bir müşteri ve cihaz seçilerek arıza açıklamasıyla servis kaydı açıldığında benzersiz takip numarası ve `Alındı` durumu görünür.
- Kullanıcı aynı numarayla kaydı bulur, `İnceleniyor` durumuna geçirir ve geçmişte iki durumu sırasıyla görür.
- Uygulama yeniden açıldığında kayıt, güncel durum ve geçmiş korunur.
- Zorunlu alan eksikse ekran düzeltilecek alanı gösterir. Geçersiz geçiş veri değişikliği oluşturmaz. Bulunamayan takip numarası için anlaşılır sonuç gösterilir.

**Doğrulama**

- Windows üzerinde derleme ve masaüstü demo senaryosu çalıştırılır.
- İzinli ve izinsiz geçiş iş kuralı seviyesinde test edilir. Kayıt ve tarihçe için kalıcılık kontrolü yapılır.
- Sonuçlar, çalıştırılan komutlar ve açık işler `STATUS.md` dosyasına yazılır. İlk aşamanın öğrenme çıktısı, bir kullanıcı işleminin formdan C# sınıflarına, iş kuralına ve veritabanına nasıl aktığını açıklayabilmektir.

## Codex ile geliştirme ve Git akışı

- Codex, yol haritası ve `STATUS.md` üzerinden sıradaki küçük işi seçer. İlgili gereksinimi, kabul ölçütünü ve doğrulama yöntemini birlikte taşır. Görev için gerekli dosyaları okuyup uygulamayı geliştirir, derler, test eder ve değişiklikleri inceler.
- Git deposu oluşturulduğunda anlamlı işleri issue veya yerel görev kaydıyla izle, gerektiğinde kısa ömürlü dal aç ve küçük commit’ler kullan. GitHub bağlandığında PR açıklamasına kabul ölçütleri, test sonucu ve ilgili görev bağlantısı eklenir. Uzak depoya gönderme, birleştirme ve sürüm yayımlama proje sahibinin yetkisindedir.
- Geliştirme boyunca `STATUS.md` son doğrulamayı ve bir sonraki görevi, karar kayıtları önemli tercihlerin gerekçesini taşır. Böylece başka bir Codex oturumu veya geliştirici ilgili dosyalardan devam edebilir.
- Her aşama bir çalışan demo ile biter. Codex demodan sonra bir sonraki işi belirler. Proje sahibi kapsamı, önemli teknoloji seçimlerini ve gerçek servis iş kurallarını değerlendirir.

## Kurumsal yol haritası

Aşamalar bir teslim tarihi hesabıyla kurulmadı. Pilot için önce veri bütünlüğü ve yetki, sonra kabulden teslime operasyon değeri, ardından güvenilir işlem verisine dayanan analitik ve otomasyon gelir. Her aşamada yeni özellik uçtan uca, adlandırılmış bir işletme rolünün işini tamamlar. Akademik sürüm WinForms, DevExpress, yerel veri, cihaz CRUD ve gerçek yerel AI ile ayrıca doğrulanır. Gereksinim kimlikleri ve kabul senaryoları [kurumsal matriste](docs/TRACEABILITY.md#kurumsal-gereksinim-matrisi) tutulur.

| Aşama | Yatırım önceliği ve kapsam | Çıkış kabulü |
| --- | --- | --- |
| **E0 · Güvenli başlangıç** | K1–K6 onayı. Çalışan kaynak sürümünü sabitle. Sentetik ve tekrar üretilebilir prova, build ve geçiş kontrol listesi. İlk kullanım senaryosu olarak servis kabulü için UI–uygulama sınırını tasarla. Uyumlu araç zinciri ve lisans yolu belirlenir. | Koruma testi, eski şema yükseltmesi ve temiz kurulumdan temel akış geçer. Akademik yerel profil çalışır. Tasarım ve sağlayıcı spike’ı için kabul kararı belgelenir. |
| **E1 · Kurumsal temel** | Uygulama sınırı, API spike’ı, şirket-şube-depo kapsamı, kullanıcı/izin/audit, PostgreSQL staging, aktarım ve yedekten dönüş. Önce bir okuma ve bir yazma senaryosu. | İki şube, iki rol ve en az iki eşzamanlı kullanıcıyla izinsiz işlem, geçersiz kapsam, eski sürüm ve tekrar istekleri test edilir. Staging uzlaştırması ve geri dönüş tatbikatı başarılı. |
| **E2 · Atölye pilotu** | Ortak WinForms kabuğu, operasyon merkezi, Customer 360 ve Device DNA çekirdeği, kabul sihirbazı, iş emri, Grid/Kanban, teklif, rezervasyon, kalite, garanti ve **RT-015 PDF kabul/teslim fişi**. Yetkiye bağlanan yerel belge ve kanıt alanı. | Bir şube sentetik kabulden teslime tüm zinciri uygular. Ret/iptal, stok yok, başarısız test ve yeniden onarım adımları tutarlı durum ve geçmiş bırakır. Diğer şubenin verisi görünmez. |
| **E3 · Çok şubeli operasyon** | Vardiya/kapasite, depolar arası transfer ve lot, uyumluluk, tedarik, SLA ve periyodik bakım. Garanti karar kapsamı ve servis fiyatına bağlı onay. | İki şubede kısmi alım, lot takibi, iade ve kapasite/SLA senaryosu mutabakatı sağlanır. İnsan tarafından seçilen yeniden atama ve takvim değişikliği audit’te izlenir. |
| **E4 · Finans ve ölçüm** | Tahsilat, iade, gerçekleşmiş parça/işçilik maliyeti, kârlılık ve yetkili gelişmiş raporlar. | Sipariş, stok hareketi, teklif, tahsilat, iade ve maliyet toplamları örnek finans veri setinde uzlaşır. Ölçü tanımları ve dönem sınırları testlidir. |
| **E5 · Karar desteği** | Fault Intelligence ve Repair Memory ile başla. Veriler yeterliyse RepeatGuard, Smart Dispatch, Repair or Replace, Profit Intelligence, Service Simulator ve Repair Copilot’u sırayla ekle. | Etiketli örneklerde mevcut temel yöntemle karşılaştırma yapılır. Kaynak izlenebilirliği, düşük güven davranışı, yetki, insan onayı ve model arızasında operasyonun sürmesi doğrulanır. |
| **E6 · Dış kanallar** | Erişim ve işletim olgunlaştığında müşteri portalı, dış teklif onayı, SMS/e-posta adaptörleri, olay teslimi ve entegrasyon sözleşmeleri. | Müşteri ve şube izolasyonu, süreli bağlantılar, dış kanal teslim hataları, yeniden gönderim sınırı, dış güvenlik incelemesi ve destek prosedürü test edilir. |

**E0 sonucu.** Yerel akademik sürüm etiketlendi. WinForms servis kabulü, ortak uygulama servisine bağlandı. [Uygulama servisi](src/RepairTwin.Application/ServiceIntake.cs)

**E1 kabul, yetki, sahiplik, denetim ve rol dilimleri.** İki şubeli kabul ve takip sorgusu, sentetik SQLite ve PostgreSQL profillerinde geçti. PostgreSQL, kapsamı uyuşmayan ilişkileri reddetti ve API yeniden başladığında kabul kaydını korudu. Kabul ile denetim kaydı birlikte yazılır. Yazma veya commit hatasında iki satır da geri alınır. Aynı şubede kabul açma ve denetim okuma ayrı rollere bağlıdır. [HTTP testleri](tests/RepairTwin.Tests/ServiceIntakeApiTests.cs) · [Rol ve denetim testleri](tests/RepairTwin.Tests/PostgreSqlAcceptanceAuditTests.cs)

**E1 sentetik aktarım provası.** İki ilk kabul, açık şirket, şube ve cihaz eşlemesiyle boş PostgreSQL hedefine taşındı. Alanlar ve takip numaraları uzlaştırıldı. Planlı rollback ve ikinci kayıttaki FK hatası toplu geri almayı doğruladı. [Aktarım testleri](tests/RepairTwin.Tests/PostgreSqlIntakeTransferTests.cs)

**E1 yedekten geri yükleme provası.** PostgreSQL yedeği ayrı bir hedefe yüklendi. Uygulama şeması, şube ve rol yetkileri, denetim FK'si ve bir sonraki takip numarası karşılaştırıldı. Geri yüklenen tekrar anahtarı orijinal takip numarasını döndürdü. [Geri yükleme testi](tests/RepairTwin.Tests/PostgreSqlBackupRestoreTests.cs)

**E1 yinelenen kabul istekleri ve sürüm denetimi.** PostgreSQL API’si eşzamanlı tekrar isteklerinden tek kabul ve denetim kaydı oluşturur. İki yetkili personel aynı kabulü aynı sürümle incelemeye aldığında bir durum geçişi yazılır. Eski sürüm `412` döndürür. [Tekrar testleri](tests/RepairTwin.Tests/PostgreSqlIntakeIdempotencyTests.cs) · [İnceleme testi](tests/RepairTwin.Tests/PostgreSqlInspectionVersionTests.cs)

**E1 depo kapsamı.** İki sentetik şubeye birer depo bağlandı. PostgreSQL, şirket ve şube eşleşmesini bileşik yabancı anahtarla, depo kodunu şube içi benzersizlikle denetler. Yükseltme ve yedekten geri yükleme sınandı. E2’nin ilk işi yerel kabul ve teslim belgeleridir. [Depo testleri](tests/RepairTwin.Tests/PostgreSqlWarehouseScopeTests.cs)

**E2 RT-015 yerel PDF fişleri.** Kabul ve teslim belgeleri seçili takip numarasından okunur. Teslim belgesi kayıtlı son onarım, bağlı kalite kontrolü ve varsa garantiyi gösterir. Uzun Türkçe metin ve eski kayıt çıktısı doğrulandı. [Fiş testleri](tests/RepairTwin.Tests/ServiceReceiptTests.cs) · [Canlı demo](docs/teslim/CANLI_DEMO.md)

**E2 yerel kapanış.** İptal ve onarılamaz kapanışlarında gerekçe, durum olayı ve açık rezervasyonların çözülmesi aynı SQLite işleminde yazılır. Eski sürüm, eşzamanlı rezervasyon ve ara adımda geri alma sınandı. [Kapanış testleri](tests/RepairTwin.Tests/ServiceClosureTests.cs)

**E2 yerel kritik stok.** Katalogda ikmal eşiği, ayrılan miktar düşüldükten sonraki stokla karşılaştırılır. Rezervasyon değişiklikleri kritik sonucu etkiler. Sonraki merkezî masaüstü bağlantısı iki kullanıcılı pilotun temelidir. Kısmi tedarik, stok hareketi ve açık sipariş adedini aynı süreçte birleştirecek. [Stok testleri](tests/RepairTwin.Tests/StockThresholdTests.cs)

**E2 merkezî okuma ve inceleme.** Ayrı WinForms pilotu aynı kabulü iki personel oturumunda açabilir. İşlem yetkisi API’de doğrulanır. Masaüstü PostgreSQL kaydından aldığı sürüm etiketini kullanır ve eski kopya sunucuda reddedildiğinde yeniden sorgulama ister. [Pilot testleri](tests/RepairTwin.Tests/CentralIntakeClientTests.cs)

**E2 merkezî yeniden onarım ve teslim.** Bir kalite bulgusu, aynı takip numarası altında atölyeye dönüşü ve yeni onarım girişini tetikler. Yeni onarıma ait başarılı kontrol teslimi açar. Ayrı kayıtlar iş emri sürümünü, kararları ve notları izlenebilir tutar. [Akış testleri](tests/RepairTwin.Tests/PostgreSqlReworkTests.cs)

**E2 merkezî depo stoku.** Şirket kataloğu, şubelerin ayrı miktar ve ikmal eşiği taşıyan depo bakiyelerine bağlanır. Atölye iş emrine parça ayırmadan önce kendi deposundaki kullanılabilir miktarı görür. [Depo stok testleri](tests/RepairTwin.Tests/PostgreSqlWarehouseInventoryTests.cs)

**E2 merkezî iş emri rezervasyonu.** Son parça eşzamanlı isteklerde tek işe ayrılır. Rezervasyon, kullanma ve serbest bırakma stok hareketiyle birlikte yazılır. WinForms, işin kendi tahsisini depodaki miktardan ayrı sütunlarda gösterir ve yanıt kaybında açık tekrar sunar. [İş emri stok hareketi testleri](tests/RepairTwin.Tests/PostgreSqlWorkOrderPartMovementTests.cs)

**E2 gerekçeli merkezî kapanış.** İptal ve onarılamaz adımları ayrı izinle yönetilir. Kapanış gerekçesi, çözülmüş rezervasyonlar ve kapanış sürümü aynı PostgreSQL işleminde kalıcılaşır. Sonraki iş emri yazma girişimleri reddedilir. [Kapanış testleri](tests/RepairTwin.Tests/PostgreSqlServiceClosureTests.cs)

**E2 merkezî teklif ve karar.** Teklif sürümü parça ve işçilik fiyatlarını saklar. WinForms’ta eski ve yeni sürümler gezilebilir. Müşteri kararı kanal ve personelle aynı sürüme bağlanır. Bekleyen ya da reddedilen teklif onarımın tamamlanmasını ve parça tüketimini engeller. [Teklif testleri](tests/RepairTwin.Tests/PostgreSqlWorkOrderQuoteTests.cs)

**E2 operasyon merkezi ve Customer/Device DNA API çekirdeği.** Operasyon özeti ve atölye kuyruğu aynı PostgreSQL güncel durum görünümünü kullanır. Son onarım sürümüne bağlı kalite sonuçları sayılır; yeniden onarıma dönen iş eski kalite kararını devralmaz. `operations.read` ve `customer.read` izinleri şirket/şube üyeliğiyle denetlenir. Cihaz listesi ve cihaz servis geçmişi kararlı sayfalama ve şube kapsamında sunulur. Müşteri ilişkisi bileşik FK ile şube dışı cihaz bağlamasını önler; eski bağlantısız cihazlar okunabilir kalır. **WinForms operasyon merkezi eklendi; Device DNA detay ekranı ve canlı Windows smoke kabulü açık.** Migration 20/21, API yetkisi, tarihçe, yedek/geri yükleme ve SQLite/PostgreSQL regresyon kanıtları [STATUS.md](STATUS.md#son-doğrulama) içindedir.

### Aşama kapılarında doğrulama

- **Sürekli regresyon.** Core kuralları, SQLite entegrasyonu, sağlayıcıya özgü PostgreSQL entegrasyonu, API yetki ve idempotensi testleri ile Windows kiosk/masaüstü manuel senaryoları ayrı sonuç gösterir. Temel test koşulları geçmeden aynı aşamaya yeni özellik eklenmez.
- **Pilot öncesi.** Şube izolasyonu ve kaynak yetkileri, yarıda kesilen işlemin yeniden denenmesi, belge erişimi ve yedekten dönüş kanıtlanır. Deneme lisansı, kurulum ve geri alma başarıları ayrıca kayıtlıdır. Yük adayları pilot iş hacmine ve zaman dilimine göre belirlenir.
- **AI yayın kapısı.** Aynı etiketli örneklerle yanlış öneri, kaynak doğruluğu, arama kalitesi, öneri kabulü ve model hata oranı ölçülür. Yanıt yoksa kullanıcı normal iş akışını sürdürebilir. AI işlemlerinin pilot veri yetkileri diğer API işlemleri gibi sınanır.
- **Ticari pilot kararı.** Yetkili pilot sahibi, test verisi/kullanım izni, geri dönüş penceresi, izleme ve destek sorumlusu belirlenir. Üretim veri transferi ve dış yayın ayrı karar adımlarıdır.

### Satışa hazır çok kullanıcılı ürün

İlk ticari kurulum bir teknik servis işletmesinin birden çok şubesine hizmet eder. Personel WinForms ve DevExpress istemcisinden ortak ASP.NET Core API’sini kullanır. PostgreSQL merkezi iş verisini tutar. Yerel SQLite profili akademik demo ve masaüstü regresyonu için ayrı çalışır. [Onaylanan mimari](docs/DESIGN.md#toplu-onay-paketi)

| Öncelik | Çıkışta aranacak kanıt |
| --- | --- |
| E2 · Tek şubede çalışan iş akışı | Kabul personeli, teknisyen ve atölye sorumlusu, WinForms üzerinden kabulden teslime aynı merkezi kaydı kullanır. Teklif, stok ayırma, kalite, tekrar onarım ve PDF belgeleri aynı takip numarasından izlenir. İptal veya onarılamayan iş kapatıldığında açık stok rezervasyonu çözülür ve gerekçe saklanır. |
| E2–E3 · Birden çok kullanıcı ve şube | İki şube ve eşzamanlı personelle müşteri, cihaz, iş emri, stok ve belge erişimi sınanır. Rol iptali, eski sürüm, yinelenen istek ve bağlantı kesintisinde kayıtlar tutarlı kalır. Kabul sayısı, açık işler ve stok hareketi operasyon ekranıyla uzlaştırılır. |
| E3–E4 · Pilot işletimi | Yetkili kullanıcı, kurulum ve yükseltme provası, lisans, erişim günlüğü, şifreli yedek, izleme ve destek sorumluluğu belirlenir. Temsili iş hacminde yanıt süreleri, geri yükleme süresi ve kabul edilebilir veri kaybı ölçülür. |
| E4 · Ticari yayın | Pilot işletme kabulü, dağıtım lisansı, paket ve sürüm desteği, müşteri verisi saklama ve dışa aktarma akışı tamamlanır. Gerçek veri geçişi ve dış yayına geçiş, mevcut onay sınırlarına göre ayrı değerlendirilir. |

Merkezî pilotta kabul, inceleme, sürümlü atama, onarım, ayrı kalite kontrolü, başarısız kontrolden sonra atölyeye dönüş ve yeni onarımla teslim aynı takip numarasıyla Windows’ta doğrulandı. İki şubenin depo stokları ayrı görüntülendi. Farklı bilgisayarlardan erişim, dağıtım lisansı ve ticari işletim kendi kabul koşullarıyla doğrulanacak. [Güncel doğrulamalar](STATUS.md#son-doğrulama)

### Ticari yol haritası · Aralık 2026 pazar araştırması

15 Aralık 2026'da Türkiye'deki 13 ve yurt dışındaki 10 servis yazılımı, Türkiye mevzuatı ve RepairTwin kodu karşılaştırıldı. Ayrıntılı rapor depo dışında, proje dosyalarında tutulur. Kullanıcı 16 Aralık'ta şu sırayı onayladı: önce akademik teslim (21 Aralık), ardından ticari geliştirme; ticari geliştirmenin ilk işi gerçek kimlik doğrulama.

**Bulgu.** Türk rakipler (Evobulut, Takip Online, SerPro, FixHUB vb.) aylık yaklaşık ₺130–1.000 aralığında bulut üründür. Girişsiz takip linki, online teklif onayı, SMS/WhatsApp, fotoğraf ve imza, e-Fatura/e-Arşiv bu segmentte standarttır. Satıcı sayfalarının hiçbirinde denetim kaydı, kalite kapılı teslim ve sürümlü onay görülmedi. RepairTwin'in iş akışı çekirdeği daha derin, müşteriye dönük yüzü ise eksiktir. Fiyatla veya özellik sayısıyla yarışılmaz.

**Konumlanma: ispat edilebilir servis.** Satış Sonrası Hizmetler Yönetmeliği servis fişini, süre takibini ve 3 yıllık kayıt saklamayı servise yükler. Üç farklılaştırıcı seçildi:

1. **Kanıt zinciri ve uyum motoru.** Zaman damgalı onaylar, fotoğraf, kalite kararı ve teslim tek zaman çizelgesinde; iş günü sayaçları ve yasal süre uyarıları; anlaşmazlık için tek tıkla dosya. Yönetmelik ekindeki süre değerleri birincil kaynaktan doğrulanmadan ürüne konmaz.
2. **Zincir yönetişimi.** Şube ve teknisyen bazında ilk seferde düzeltme, geri dönüş ve kalite metrikleri; stok, indirim ve iptaller için anomali raporu.
3. **Ülke dışına veri göndermeyen, kaynak gösteren yapay zekâ.** İşletmenin kendi onarım geçmişinden benzer kayıt önerisi; personel onaylı müşteri mesajı taslağı. Yapay zekâ ana ürün değil, kanıt zincirini güçlendiren katmandır.

| Faz | Kapsam | Tür | Bitiş ölçütü |
| --- | --- | --- | --- |
| T0 · Teslim ve karar (Aralık 2026) | Akademik teslim; ticari lisans modeli (depo herkese açık); DevExpress ticari lisans kararı; 1–3 pilot işletme adayı | Karar | Kararlar DESIGN.md'de kayıtlı |
| T1 · Güvenli çekirdek | Gerçek kullanıcı ve parola (özetli saklama), süreli ve iptal edilebilir oturum, hesap kilitleme, masaüstü giriş ekranı, anahtarların konsola yazılmaması, TLS, kullanıcı/rol yönetim ekranı, kurulum paketi ve güncelleme | Zorunlu | [Kimlik doğrulama kararı](docs/security/ADR-001-authentication.md) uygulanmış; olumsuz senaryo testleri geçiyor |
| T2 · Müşteri yüzü | Girişsiz takip linki ve QR, linkle teklif onayı, SMS ve WhatsApp bildirimleri (İYS ayrımıyla), fotoğraf ve imza, servis fişi alan denetimi, KVKK aydınlatma metni | Zorunlu | Pilot işletmede gerçek bir fiş uçtan uca kesilir |
| T3 · Para akışı | Tek özel entegratörle e-Arşiv/e-Fatura, ödeme linki ile tahsilat | Zorunlu (yasal) | Entegratör test ortamında belge kesilir ve iptal edilir |
| T4 · Farklılaşma | Uyum motoru ve kanıt dosyası, teknisyen ve şube metrikleri, barkod ve tedarikçi siparişi | Ayırt edici | Pilot metrikleri (onay süresi, teslim süresi, geri dönüş) ölçülür |
| T5 · Zincir ve yapay zekâ | Benzer onarım önerisi (değerlendirme setiyle), süre/fiyat tahmini, anomali raporları, açık API ve webhook, kurumsal sözleşme ve SLA | Ayırt edici | Yapay zekâ çıktısı kaynak kayıtlarıyla denetlenebilir |

Doğrulanmamış varsayımlar: yönetmelik ekindeki azami tamir süreleri, WhatsApp'ın Türkiye birim fiyatları, ekranda atılan imzanın ispat gücü, DevExpress dağıtım koşulları ve 2027 e-belge eşikleri. Bunlar ilgili faz başlamadan birincil kaynaktan doğrulanır.

### Mevcut belgeleri güncelleme planı

| Belge | Tek sahibi olduğu bilgi | Ne zaman değişir |
| --- | --- | --- |
| [PROJECT_CONTEXT.md](PROJECT_CONTEXT.md) | Kullanıcı vizyonu, değişmez sınırlar ve eski kararların bağlamı. | Ürün vizyonu veya yetki sınırı değiştiğinde. |
| [docs/DESIGN.md](docs/DESIGN.md) | Mevcut durum kanıtı, hedef mimari, UI/UX, güvenli geçiş ve karar durumu. | Önemli bir karar verildiğinde veya ölçülen davranış öneriyi değiştirdiğinde. |
| [docs/TRACEABILITY.md](docs/TRACEABILITY.md) | Föy maddeleri ve 29 kurumsal gereksinimin bağımlılık, kabul ve kanıtı. | Bir gereksinim uygulandığında ilgili doğrulama sonucu burada güncellenir. |
| Bu yol haritası | İş sırası, bağımlılık ve aşama kapıları. | Pilot ihtiyacı, risk veya tamamlanma koşulu değiştiğinde. |
| [STATUS.md](STATUS.md) | Son doğrulama, açık karar ve tek sıradaki iş. | Her geliştirme oturumunun sonunda. |
| [README.md](README.md) | Çalışan sürümün kurulum ve kullanım adımları. | Gerçek çalışma profili veya kurulum değiştiğinde. |
| [Canlı demo](docs/teslim/CANLI_DEMO.md) ve [proje raporu](docs/teslim/RepairTwin_AI_Proje_Raporu.pdf) | Akademik teslim senaryosu, son ekranlar ve kullanılan AI desteği. | Akademik kapsam dondurulduğunda güncel uygulamayla tek seferde. |
