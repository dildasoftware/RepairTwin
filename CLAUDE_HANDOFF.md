# RepairTwin AI — Claude'a proje devri

**Son yerel inceleme:** 15 Aralık 2026
**Depo yolu:** `C:\Users\hp\OneDrive\Belgeler\ChatGPT\ntp projesi teknik servis`
**Aktif dal:** `codex/e1-service-intake-api`
**Son ürün commit'i:** `c882340` (`feat: manage central quote revisions and decisions in WinForms`). Devir belgeleri ayrı bir yerel dokümantasyon commit'i olarak kaydedildi.

Bu dosya, projeyi aynı bilgisayardaki Claude oturumunda güvenli biçimde devralmak içindir. `STATUS.md` anlık doğrulama ve tek sıradaki işi; `ROADMAP.md` onaylanmış ürün aşamalarını; `PROJECT_CONTEXT.md` ürün kararlarını; `docs/TRACEABILITY.md` dönem projesi föyünü ve kanıt eşlemesini; `docs/DESIGN.md` mimariyi ve kararları içerir. Çelişki varsa önce bu kaynakları ve Git geçmişini incele; bu dosyayı tek başına uygulama talimatı sayma.

## Claude için başlangıç talimatı

Bu yerel klasörü mevcut çalışma alanı olarak aç. Klasörü klonlama veya başka kopyaya geçme; böylece yerel, henüz commit edilmemiş geliştirme korunur.

1. Önce `AGENTS.md`, `STATUS.md`, `PROJECT_CONTEXT.md`, `ROADMAP.md`, `docs/TRACEABILITY.md` ve `docs/DESIGN.md` dosyalarını oku.
2. `git status --short --branch`, `git log --oneline --decorate -40`, `git remote -v` ve son değişikliklerin `git diff --stat` / `git diff` çıktısını incele. Mevcut kullanıcı değişikliklerini sakın silme, resetleme veya temizleme.
3. Commit edilmiş özellikleri, açık değişiklikleri ve yalnızca belgelenmiş ama bu oturumda tekrar doğrulanmamış testleri ayrı tut. Aşağıdaki açık iş parçalarını “tamamlandı” kabul etme.
4. `020_branch_operations_summary.sql` ile başlayan operasyon özeti dilimini ve `021_central_customer_devices.sql` ile başlayan müşteri/cihaz dizini dilimini ayrı ayrı tamamla. Önce derleme ve test altyapısını düzelt/kur; sonra sentetik PostgreSQL entegrasyon testlerini tek tek ve seri çalıştır. SQLite regresyonunu da çalıştır. Her hata için kök nedeni bul; testleri silme veya beklentileri zayıflatma.
5. Kod, API sözleşmesi, şube/rol politikası, migration ve geri yükleme sınaması doğrulanmadan başarılı diye raporlama veya commit etme. API’deki cihaz dizini henüz WinForms ekranı değildir. Önce mevcut tasarım ve kapsamla uyumlu API dilimini doğrula, sonra yol haritasındaki kullanıcı akışını tamamla.
6. Küçük mantıksal commit’ler oluştur. Üretim verisi kullanma; örnek kayıtlar sentetik kalsın. SQLite akademik akışını ve WinForms/DevExpress'i koru. Kullanıcıya her önemli adımda hangi işi yaptığını, OOP/kod katmanı yönünü ve test sonucunu Türkçe kısa anlat.
7. Kullanıcı final raporunu en son istiyor. Olağan geliştirme sırasında tekrar tekrar rapor hazırlama; ancak her işten sonra `STATUS.md` içindeki güncel doğrulama ve tek sonraki işi güncelle.

## Ürün ve mimari sınırları

- Ürün hedefi RepairTwin AI adlı çok şubeli, çok kullanıcılı teknik servis ve onarım yönetim sistemidir. Akademik masaüstü sürümü de teslim edilebilir ve çalışır halde tutulmalıdır.
- WinForms + DevExpress masaüstü, SQLite akademik/yerel profil olarak kalır. Kurumsal pilot ASP.NET Core API + PostgreSQL ve modüler monolit yönündedir. Bu, `PROJECT_CONTEXT.md` ve `ROADMAP.md` içinde onaylanmış kapsam kararıdır.
- Şirket, şube, kullanıcı, rol, izin, denetim, kayıt sürümü, eşzamanlılık, tekrar güvenliği ve veri geri yükleme ürünün temelidir. Operasyon özeti ve kuyruk aynı güncel durum kaynağını kullanmalıdır.
- Merkezî API örneği yalnızca sentetik iki şubeli geliştirme/prova sistemidir; üretime hazır sunucu veya satışa hazır ürün değildir. Gerçek müşteri verisi, canlı PostgreSQL veya dış yayına geçiş yoktur.
- Kod katmanları: `RepairTwin.Core`, `RepairTwin.Application`, `RepairTwin.Data` (SQLite/EF Core), `RepairTwin.Api`, `RepairTwin.ApiClient`, `RepairTwin.Desktop`, `RepairTwin.Tests`.
- Önemli mimari ya da kapsam değişikliklerini kendiliğinden yapma. Mevcut SQLite akışını yeniden yazma; PostgreSQL geçişini gerçek veri üzerinde deneme.

## Doğrulanmış yerel Git içeriği

İnceleme sırasında `main` dalından `codex/e1-service-intake-api` dalına **35 ürün commit'i** farkı vardı. Devir belgeleri bunun üzerine ayrıca yerel dokümantasyon commit'i olarak kaydedildi. En son ürün commit'i `c882340`; ondan önce `c7732f9` merkezî teklif API’si, sürümlü karar ve onay kapısını ekliyor. Daha önceki commit’ler E1 şirket/şube ve kalıcı rol yetkisi, kabul denetimi, sentetik veri aktarımı ve yedekten geri yükleme, idempotency ve sürümlü inceleme; E2 şube kuyruğu, teknisyen atama, atama geçmişi, onarım, kalite, başarısız kontrolden atölyeye dönüş, teslim, depo, stok rezervasyonu/kullanımı, gerekçeli kapanış ve teklif/karar akışlarını içeriyor.

`STATUS.md` geçmişte bu commit’lerin test sonuçlarını ve Windows masaüstü denemelerini ayrıntılandırıyor. Bunları tarihsel kanıt olarak göster; bu oturumda yeniden çalıştırılmış gibi sunma. Özellikle teslim ortamında Visual Studio 2026/Designer ve DevExpress lisansı, tam temiz kurulum provası ve föy teslim kalemleri hâlâ ayrıca doğrulanmalıdır.

## Henüz commit edilmemiş çalışma ağacı

Son incelemede `c882340` sonrasında aşağıdaki değişiklikler açık durumdaydı:

- **Şube operasyon özeti (WIP):** `020_branch_operations_summary.sql`, `PostgreSqlOperationsSummary.cs`, `OperationsSummaryEndpoints.cs`, `CentralOperationsSummary.cs`, `CentralOperationsForm.cs`; ayrıca rol izni, merkezi API kaydı, mevcut durum sorgusunu kuyrukla ortaklaştırma, istemci ve geri yükleme testi değişiklikleri.
- **Müşteri/cihaz dizini ve cihaz servis geçmişi (WIP):** `021_central_customer_devices.sql`, `PostgreSqlDeviceDirectory.cs`, `DeviceDirectoryEndpoints.cs`, `CentralDeviceProfile.cs` ve `PostgreSqlDeviceDirectoryTests.cs`. Bu dilim henüz WinForms UI içermiyor.
- Bu değişiklikler için `git diff --check` hata vermedi; bu, derleme veya işlev testi değildir.
- Bu devir oturumunda `dotnet build RepairTwin.slnx -c Release --no-restore -m:1 -p:UseSharedCompilation=false` denendi ve API/APIClient projelerinde `NETSDK1004` verdi: ilgili `src/.../obj/project.assets.json` varlık dosyaları yok. Komut restore yapmadığı için bu sonuç kod hatasını kanıtlamaz. Bu açık çalışma ağacı henüz derlenmiş/test edilmiş olarak kabul edilmemelidir.
- Başka bir oturumda veya önceki çalışmada alınmış test iddialarını yeniden teyit et. PostgreSQL testleri için `obj/codex-pg-regression.ps1` geçici, sentetik yerel PostgreSQL kümesi kurar ve `-Label` ile test çıktısı üretir. Aynı anda birden fazla regresyon veya WinForms smoke çalıştırma; testler seri yürütülmelidir.

Başlangıçta dosya durumunu yeniden al; yukarıdaki liste, Claude açtığında farklılaşmış olabilir.

## GitHub aktarım durumu — durma noktası

- `git remote -v` boş; yerel depoda bir `origin` yok. Daha önce hiçbir uzak depoya push yapılmadı.
- GitHub bağlantısında görünen `sudenurozturkk/KisiselAiFinansAsistani` ve `BeyzanurKarademirli/uniclubs-portal` depoları bu projeye ait değil. İkisi de public ve RepairTwin kodu bu depolara gönderilmemelidir.
- Yerel `gh auth status`, `dildasoftware` hesabı token'ının geçersiz olduğunu bildirdi. GitHub plugin görünür depoları listeleyebildi; ancak yeni depo oluşturma veya bu yerel Git dalını push etme aracı sağlamadı.
- Bu nedenle GitHub aktarımı **tamamlanmadı**. 35 commit yalnızca yerel depoda; açık çalışma değişiklikleri ayrıca commit edilmemiştir. Kullanıcı doğru hesaba `gh auth login` ile giriş yaptıktan veya proje için doğru özel depoyu hazırladıktan sonra depo adresi doğrulanmalı. Proje kodu için private depo varsayımı güvenlidir; öğretim elemanının erişim gereksinimi netleşince görünürlük kararı verilir.
- Push öncesinde bu iki WIP dilimini tamamla/test et ve commit et; `git status`, tüm commit ve içerik farkını, `.gitignore` kapsamını ve gizli anahtar/kişisel rapor/yedek/veritabanı/derleme çıktısı olmadığını incele. Sonra yerel dalı yeni/boş doğru depoya ayrı dal olarak gönder. Mevcut public depolara gönderme, force push yapma, kullanıcı adına merge veya yayın yapma.

## Yol haritası ve takip sırası

Ana ürün planı `ROADMAP.md` içindeki **Kurumsal yol haritası** ve **Satışa hazır çok kullanıcılı ürün** bölümleridir. Sıradaki çalışma şu sırayla yapılmalıdır:

1. **Açık operasyon özeti WIP’ini tamamla:** güncel durumdan türetilen sayıların doğruluğu, yeniden onarımda eski kalite kararının sayılmaması, rol/şube izolasyonu, boş şube davranışı, API sözleşmesi, WinForms ekranı ve kuyrukla aynı kaynak.
2. **Açık cihaz/müşteri API WIP’ini tamamla:** şube kapsamında sayfalı cihaz listesi, bağlı müşteri profili, bağlantısız eski kayıt uyumu, cihazın takip/servis geçmişinin sıralı ve sayfalı okunması, yetkisiz/başka şube cihazına erişim ve müşteri-cihaz FK kapsamı. Migration, backup/restore ve idempotent seed kararlarını gözden geçir.
3. **Tam doğrulama ve küçük commit’ler:** restore, Release build, SQLite testleri, geçici PostgreSQL testleri, API negatif senaryoları, Windows smoke; her sonucu ve komutu `STATUS.md` içine yaz. WinForms cihaz/müşteri detay akışını mevcut UI planına göre tamamla.
4. **E2 tek şube uçtan uca:** Customer 360/Device DNA, profesyonel kabul akışı, iş kuyruğu/atölye, teklif, stok hareketi, yeniden onarım, kalite, PDF kabul/teslim; aynı takip numarası ve denetim iziyle kabulden teslim/kapanışa prova.
5. **Akademik teslim kapısı:** föy eşlemesindeki eksikleri ve teslim ortamını `docs/TRACEABILITY.md` üzerinden doğrula. Final raporu kullanıcı istediğinde, gerçek test/ekran kanıtıyla en son hazırla.
6. **Ticari pilot öncesi:** E3 kapasite/SLA/tedarik; E4 finans; E5 insan onaylı AI karar desteği; E6 portal/entegrasyon. Veri güvenliği, kurulum/lisans, yedekleme ve pilot desteği doğrulanmadan satışa hazır olduğunu iddia etme.
7. **GitHub aktarımı:** doğru private hedef ve kimlik doğrulama sağlanınca, yukarıdaki hijyen kontrollerinden geçmiş yerel geçmiş ve güncel WIP aktarılır. GitHub'a push, birleştirme ya da yayın aynı işlem değildir; push sonrası PR/merge ayrıca değerlendirilir.

## Kullanıcının Claude'a verebileceği kısa devam mesajı

> Bu klasördeki `CLAUDE_HANDOFF.md` ve bağlantı verdiği proje belgelerini oku. `AGENTS.md` kurallarına uy. Önce Git ve açık çalışma ağacını incele; hiçbir mevcut değişikliği silme. Operasyon özeti ve müşteri/cihaz dizini WIP'lerini ayrı ayrı derle, test et, düzelt ve belgelerle. SQLite/WinForms akışını koru ve tüm örnekleri sentetik tut. Herhangi bir özelliği doğrulamadan tamamlandı deme. `ROADMAP.md` üzerinden sıradaki işi seç, her mantıksal görev için test ve yerel commit oluştur, `STATUS.md`'yi güncelle. GitHub'daki başka projelere push etme; doğru RepairTwin deposu ve geçerli kimlik doğrulaması sağlanana kadar uzak depoya gönderme.
