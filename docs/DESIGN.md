# RepairTwin AI — Akademik sürüm tasarımı

## Hedef ve teslim sınırı

Teknik servis personeli bir cihazı teslim alır, şikâyeti kaydeder, takip numarasıyla kaydı bulur ve onarımın hangi aşamada olduğunu görür. Akademik sürüm tek bilgisayarda, tek servis personeliyle ve sentetik verilerle gösterilecek. Daha geniş ürün kapsamı [yol haritasında](../ROADMAP.md), dersin bağlayıcı maddeleri [föy eşlemesinde](TRACEABILITY.md) izlenir.

Akademik senaryo müşteri ve cihaz kaydı, servis kabulü, teknisyen atama, iş emri, teklif, parça stoku, onarım, kalite kontrol ve teslimi içerir. Cihaz ekranı ilişkili tabloda tam CRUD, servis detayı yerel AI özeti gösterir. Çok istasyonlu çalışma ve ürün analitiği yol haritasında ele alınır.

## Mimari ve teknoloji kararları

| Bölüm | Sorumluluk |
| --- | --- |
| `RepairTwin.Core` | Müşteri, cihaz ve servis kaydı modelleri. Servis kabulü ve durum geçişleri. Veri saklama arayüzü. |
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
