# RepairTwin AI — Akademik sürüm tasarımı

## Hedef ve teslim sınırı

Teknik servis personeli bir cihazı teslim alır, şikâyeti kaydeder, takip numarasıyla kaydı bulur ve onarımın hangi aşamada olduğunu görür. Akademik sürüm tek bilgisayarda, tek servis personeliyle ve sentetik verilerle gösterilecek. Daha geniş ürün kapsamı [yol haritasında](../ROADMAP.md), dersin bağlayıcı maddeleri [föy eşlemesinde](TRACEABILITY.md) izlenir.

İlk akademik sürüm, müşteri ve cihaz kaydı, servis kabulü, onarım ve teslim, ilişkili bir tabloda tam CRUD, arayüz doğrulaması ve gerçek bir AI özeti içerir. Teklif, stok, çoklu kullanıcı ve ürün analitiği sonraki kapsamda değerlendirilir. Ders konusu için sınıf kotası ve teslim takvimi öğretim elemanıyla teyit edilecek.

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
    ServiceRequest ||--|{ ServiceStatusChange : "durum geçmişi"
```

| Kayıt | İlk alanlar ve kurallar |
| --- | --- |
| Müşteri | Ad zorunlu, telefon isteğe bağlı. |
| Cihaz | Müşteri ve marka/model alanı zorunlu. Seri numarası isteğe bağlı. Sistem cihazı veritabanı kimliğiyle ayırır. |
| Servis kaydı | Mevcut bir cihaza bağlanır. Arıza açıklaması zorunlu. Kabul zamanı, takip numarası ve güncel durum gösterilir. |
| Durum geçmişi | Durum ve UTC zaman damgası saklanır. İlk tarihçe girdisi servis kabulüyle birlikte oluşturulur. |

### Servis kabulü ve durum kuralları

1. Servis kabulü bir cihaz kimliği ve temizlenmiş arıza açıklamasıyla başlar. Boş açıklama, alan sınırını aşan metin veya bulunamayan cihaz kaydı işlemi durdurur.
2. Yerel takip numarası veritabanı kimliğinden türetilir. İlk kayıt `RT-000001` biçiminde görünür. Geçersiz veya bulunamayan numara kullanıcıya anlaşılır bir mesajla gösterilecek.
3. İzinli sıra **Alındı → İnceleniyor → Onarım tamamlandı → Teslim edildi**. Durum değişiklikleri `ServiceRequest` metotlarından geçer. Onarım tamamlanırken yapılan işlem yazılır. Teslim, ekrandaki onaydan sonra kaydedilir. Geçişler önceki durum kaydından daha eski bir zamanla yapılamaz.
4. Güncel durum ve yeni tarihçe satırı aynı kaydetme işleminde yazılır. Bir başka işlem durumu değiştirmişse eski veriyi kullanan güncelleme reddedilir. Arayüz bu sonucu gösterip güncel kaydı yeniden yükleyecek.
5. Servis geçmişine bağlı cihazın fiziksel silinmesini veritabanı engeller. Akademik CRUD demosunda bağlı kaydı bulunmayan bir cihazla silme gösterilecek. Kod ve arayüzde diğer silme davranışları dar kapsamlı testlerle doğrulanacak.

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
- Her görev ilgili föy kimliklerini, kabul ölçütünü ve çalıştırılan kontrolleri kaydeder. Bir iş kuralı ve veri katmanı değişikliği testle, ekran değişikliği Windows üzerinde uygulamalı demoyla doğrulanır.
- Git geçmişi gerçek geliştirme adımlarını gösterir. GitHub’da öğretim elemanının erişimi ve temiz klondan kurulum teslim öncesi kontrol edilir. Örnek veriler sentetik, lisans ve gizli değerler yerel kalır.
- Rapor, föydeki başlıklarla birlikte veri ve sınıf şemalarını, ekran görüntülerini ve AI kullanımını içerir. Öğrenci servis akışını, kapsüllemeyi ve ilişkileri canlı demoda kendi örneğiyle açıklayabilmeli.
