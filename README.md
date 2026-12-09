# RepairTwin AI

RepairTwin AI, cihaz kabulü ve onarım takibi için geliştirilen bir C# masaüstü uygulamasıdır. Nesne Tabanlı Programlama dönem projesinin ilk demosu müşteri, cihaz ve servis kaydını aynı akışta takip edecek. Akademik sürüm DevExpress arayüzü, ilişkisel veritabanı ve çalışan bir yapay zekâ özelliği içerecek.

## Geliştirme durumu

İlk geliştirme adımı servis kabulünün C# iş kurallarını ve SQLite veri katmanını içeriyor. Güncel kanıtlar, masaüstü gereksinimleri ve sıradaki görev [STATUS.md](STATUS.md) içinde.

## Derleme ve ilk senaryoyu doğrulama

.NET 10 SDK ile proje klasöründe şu komutları çalıştır.

```powershell
dotnet restore RepairTwin.slnx
dotnet build RepairTwin.slnx --no-restore
dotnet test RepairTwin.slnx --no-build
```

Test projesi migration ile geçici bir SQLite dosyası açar ve sentetik verilerle servis kabulünü doğrular. DevExpress ekranlarının kurulum ve kullanım adımları masaüstü projesi eklendiğinde belgelenecek.

| Belge | İçerik |
| --- | --- |
| [PROJECT_CONTEXT.md](PROJECT_CONTEXT.md) | Önceki görüşmeler, ürün kapsamı ve teknik karar adayları |
| [ROADMAP.md](ROADMAP.md) | Geliştirme aşamaları, ilk senaryo ve kabul ölçütleri |
| [docs/DESIGN.md](docs/DESIGN.md) | Sınıf ve veri ilişkileri, OOP uygulaması ve servis kuralları |
| [docs/TRACEABILITY.md](docs/TRACEABILITY.md) | Dönem projesi föyü ile planlanan iş ve kanıt eşlemesi |
| [AGENTS.md](AGENTS.md) | Codex ve projeyi devralan ajanların çalışma kuralları |
