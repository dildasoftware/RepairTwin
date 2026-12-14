# RepairTwin AI — Claude'a proje devri

**Son yerel inceleme:** 15 Aralık 2026
**Depo yolu:** `C:\Users\hp\OneDrive\Belgeler\ChatGPT\ntp projesi teknik servis`
**Aktif dal:** `codex/e1-service-intake-api`
**Son özellik commit'i:** `184968a` (`feat: add branch operations summary and device directory`). Devir belgeleri ayrı yerel dokümantasyon commit'leriyle kaydedildi.

Bu dosya, projeyi aynı bilgisayardaki Claude oturumunda güvenli biçimde devralmak içindir. `STATUS.md` anlık doğrulama ve tek sıradaki işi; `ROADMAP.md` onaylanmış ürün aşamalarını; `PROJECT_CONTEXT.md` ürün kararlarını; `docs/TRACEABILITY.md` dönem projesi föyünü ve kanıt eşlemesini; `docs/DESIGN.md` mimariyi ve kararları içerir. Çelişki varsa önce bu kaynakları ve Git geçmişini incele; bu dosyayı tek başına uygulama talimatı sayma.

## Claude için başlangıç talimatı

Bu yerel klasörü mevcut çalışma alanı olarak aç. Klasörü başka kopyaya geçme. İlk iş Git durumunu ve GitHub push sonucunu doğrula.

1. Önce `AGENTS.md`, `STATUS.md`, `PROJECT_CONTEXT.md`, `ROADMAP.md`, `docs/TRACEABILITY.md` ve `docs/DESIGN.md` dosyalarını oku.
2. `git status --short --branch`, `git log --oneline --decorate -40`, `git remote -v` ve son değişikliklerin `git diff --stat` / `git diff` çıktısını incele. Mevcut kullanıcı değişikliklerini sakın silme, resetleme veya temizleme.
3. Commit edilmiş özellikleri, açık değişiklikleri ve yalnızca tarihsel belgede geçen doğrulamaları ayrı tut. Son doğrulanmış E2 özelliği `184968a` operasyon özeti ve müşteri/cihaz dizini API'sidir.
4. İlk olarak boş `dildasoftware/RepairTwin` hedefine yerel dalı aktar ve remote SHA'yı doğrula. Ardından E2 Device DNA/Customer 360 WinForms okuma ekranını mevcut API'ye bağla. WinForms operasyon özeti canlı smoke'u DevExpress değerlendirme penceresi engelini çözmeden kabul edilmiş sayma.
5. Kod, API sözleşmesi, şube/rol politikası, migration ve geri yükleme sınaması doğrulanmadan başarılı diye raporlama veya commit etme. SQLite/WinForms akademik akışını koru; sonra yol haritasındaki uçtan uca kullanıcı akışını tamamla.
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

İlk GitHub aktarımında `main` dalına 40 commit gönderildi: 36 ürün/özellik commit'i ve 4 devir dokümantasyonu commit'i. Push başarıyla tamamlandı; o aktarımın uzak ve yerel SHA'sı `88559503323ee2b1d23515f068004eeaec372ac6` olarak eşleşti. En son özellik commit'i `184968a`; ondan önce `c882340` WinForms teklif ve müşteri kararı, `c7732f9` merkezî teklif API'si, sürümlü karar ve onay kapısını ekliyor. Önceki commit’ler E1 şirket/şube ve kalıcı rol yetkisi, kabul denetimi, sentetik veri aktarımı ve yedekten geri yükleme, idempotency ve sürümlü inceleme; E2 şube kuyruğu, teknisyen atama, atama geçmişi, onarım, kalite, başarısız kontrolden atölyeye dönüş, teslim, depo, stok rezervasyonu/kullanımı ve gerekçeli kapanış işlerini içeriyor. README ve ROADMAP ilk push'ta yer aldı. Bu güncel STATUS/TRACEABILITY/CLAUDE_HANDOFF değişiklikleri commit edilip gönderilmeli; ardından güncel `HEAD` SHA'sı tekrar doğrulanmalı.

`STATUS.md` geçmişte bu commit’lerin test sonuçlarını ve Windows masaüstü denemelerini ayrıntılandırıyor. Bunları tarihsel kanıt olarak göster; bu oturumda yeniden çalıştırılmış gibi sunma. Özellikle teslim ortamında Visual Studio 2026/Designer ve DevExpress lisansı, tam temiz kurulum provası ve föy teslim kalemleri hâlâ ayrıca doğrulanmalıdır.

## Son doğrulanmış geliştirme ve açık işler

`184968a` şu özellikleri içerir:

- Şube yetkisine göre operasyon özeti. İş kuyruğuyla aynı PostgreSQL `current_service_request_stage` görünümünden beslenir; son onarım kalite kararını sayar ve rework sonrası önceki kalite kararını güncel iş gibi göstermez.
- DevExpress WinForms operasyon kartları ve operatörün şube kuyruğuna geçiş.
- `customer.read` izniyle şubeye bağlı cihaz listesi ve cihaz servis geçmişi API’si. Müşteri/cihaz ilişkisi bileşik FK, sayfalamalar kararlı; eski müşteri bağlantısız cihazlar okunabilir kalır.
- PostgreSQL migration 20/21, şema sürümleme, sentetik seed, geri yükleme snapshot'ında müşteri tabloları ve yedekten dönen cihaz listesini okuma doğrulaması.

Doğrulama: Release derlemesi `obj/codex-e2-central` artifact yoluyla başarılı (0 hata, 0 uyarı); varsayılan SQLite koşusunda 89 geçti, 51 PostgreSQL testi atlandı. PostgreSQL 18.7 geçici test kümesinde 140 test geçti, atlanan yok. Bu testler migration, iki şube, izin, tarihçe sayfalaması, eski şema uyumu, özet ve restore akışını kapsar. Üç WinForms smoke denemesi DevExpress değerlendirme `AboutForm12` penceresinde takıldı; canlı ekran kanıtı yok. Bu sonucu başarılı smoke diye sunma.

**Açık geliştirme:** cihaz/müşteri API'sine bağlanan WinForms Device DNA/Customer 360 okuma ekranı henüz yapılmadı. Operasyon merkezinin canlı Windows smoke kabulü DevExpress penceresi yüzünden doğrulanmadı. E2 kabulden teslim/kapanış uçtan uca pilotu, Visual Studio 2026/Designer ve lisans provası da ayrıca açık.

Git durumunu kontrol et. STATUS/TRACEABILITY/CLAUDE_HANDOFF içindeki son aktarım notları bu push öncesinde değiştirildi. PostgreSQL regresyonu `obj/codex-pg-regression.ps1` ile geçici yerel PostgreSQL 18.7 kümesi kurar. Testleri ve WinForms smoke'u seri çalıştır.

## GitHub aktarım durumu

- Kullanıcı `https://github.com/dildasoftware/RepairTwin` public deposunu oluşturdu ve yüklenmesini açıkça istedi. Yerel `origin` bu URL’ye ayarlandı. Boş depoya `git push -u origin HEAD:main` başarılı oldu; o ilk aktarımın yerel/uzak SHA'sı `88559503323ee2b1d23515f068004eeaec372ac6` olarak birebir eşleşti.
- Yerel dal `codex/e1-service-intake-api`, `184968a` özellik commit'ini, bütün önceki commit geçmişini ve ilk push'ta 40 commit'i içeriyordu. Bu durum/devir dosyaları sonrasında güncellendi; güncel README/ROADMAP/STATUS/TRACEABILITY/CLAUDE_HANDOFF commit'i push edilerek `git ls-remote --heads origin main` ile güncel SHA yeniden doğrulanmalı.
- `gh auth status` daha önce `dildasoftware` token'ını geçersiz bildirdi; buna rağmen `git push` Windows Git kimlik bilgisini kullanarak başarılı oldu. Yeniden auth istemeden önce güncel `git push` durumunu dene. Token veya parola isteme/kaydetme.
- Push öncesi geçmişte credential kalıpları tarandı: **54 commit, eşleşen dosya 0**. `.env`, yerel ayar, lisans anahtarı, SQLite/DB/yedek ya da kişisel rapor dosya adıyla izlenen dosya bulunmadı. `.gitignore` kontrol edildi. Repo public olduğundan her yeni içerik de aynı kontrolden geçmeli.
- Kullanıcı public depo açtığı için kaynak ve commit geçmişini bu hedefe gönderme yetkisi verdi. Force push, merge veya release yapma; yalnızca yerel commit'leri `main`e fast-forward ile gönder ve uzak SHA'yı doğrula.

## Yol haritası ve takip sırası

Ana ürün planı `ROADMAP.md` içindeki **Kurumsal yol haritası** ve **Satışa hazır çok kullanıcılı ürün** bölümleridir. Sıradaki çalışma şu sırayla yapılmalıdır:

1. **Devir güncellemesini push et:** STATUS, TRACEABILITY ve bu dosyanın mevcut diff'ini commit et, `git push` yap ve remote HEAD'i doğrula. Git credential CLI’dan farklı çalışıyor; önceki `git push` başarıyla çalıştı.
2. **Device DNA/Customer 360 WinForms:** şube erişimli cihaz listesi, müşteri özeti, seri no/model ve servis geçmişi. Sayfalama, izin, boş/hata durumları, takip kaydına güvenli gezinme; SQLite profili etkilenmemeli.
3. **Operasyon merkezi Windows smoke:** DevExpress değerlendirme `AboutForm` nedeniyle takılıyor; lisans penceresini geçerli deneme ortamında çöz, UI doğrulanmadan ekranın kabul edildiğini söyleme.
4. **E2 tek şube uçtan uca:** profesyonel kabul, iş kuyruğu/atölye, teklif, stok hareketi, yeniden onarım, kalite, PDF kabul/teslim; aynı takip numarasıyla kabulden teslim/kapanışa prova.
5. **Akademik teslim kapısı:** föy eşlemesindeki eksikleri ve teslim ortamını `docs/TRACEABILITY.md` üzerinden doğrula. Final raporu kullanıcı istediğinde, gerçek test/ekran kanıtıyla en son hazırla.
6. **Ticari pilot öncesi:** E3 kapasite/SLA/tedarik; E4 finans; E5 insan onaylı AI karar desteği; E6 portal/entegrasyon. Veri güvenliği, kurulum/lisans, yedekleme ve pilot desteği doğrulanmadan satışa hazır olduğunu iddia etme.

## Kullanıcının Claude'a verebileceği kısa devam mesajı

> Bu klasördeki `CLAUDE_HANDOFF.md` ve bağlantı verdiği proje belgelerini oku. `AGENTS.md` kurallarına uy. Önce GitHub push sonucunu ve açık dokümantasyon diff'ini doğrula. SQLite/WinForms akışını koruyup E2 Customer 360/Device DNA WinForms okuma ekranını mevcut PostgreSQL API’sine bağla. Tüm örnekleri sentetik tut, şube yetkilerini API’de koru, testleri seri çalıştır ve DevExpress `AboutForm` engelini çözmeden canlı UI doğrulamasını tamamlandı sayma. Her mantıksal görev için ayrı yerel commit oluştur, `STATUS.md`'yi güncelle. Üretim verisi kullanma, force push/merge/release yapma.
