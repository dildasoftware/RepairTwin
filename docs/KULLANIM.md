# Kullanım kılavuzu

Akademik masaüstü sürümünün (WinForms ve SQLite) ekran ekran kullanımı. Kurulum adımları [README](../README.md#kurulum-ve-çalıştırma) içindedir.

## Servis akışı

Uygulama ilk açılışta `%LocalAppData%\RepairTwin\repairtwin.sqlite` dosyasını hazırlar. Ayrı bir deneme veritabanı için çalıştırmadan önce `REPAIRTWIN_DB_PATH` ortam değişkenine bir dosya yolu ver. Test projesi sentetik verilerle geçici bir SQLite dosyası kullanır.

İlk kayıt için **Müşteri ekle** ve **Cihaz ekle** işlemlerini yap. Arıza açıklamasını girip **Servis kaydı aç** düğmesine bas. Oluşturulan takip numarasıyla kaydı bulabilir, **İncelemeyi başlat** düğmesiyle durumunu güncelleyebilirsin.

Servis kaydını açmadan önce **Kabul bilgileri** ile cihazın fiziksel durumunu ve teslim alınan aksesuarları girebilirsin. Görünür hasar seçilirse açıklama gerekir. Kayıt açıldıktan sonra bu bilgiler cihazın o kabulüne ait olur ve **Kayıt detayı → Kabul bilgileri** bölümünde okunur.

**Kayıt detayı → Kabul fişi PDF** seçili kaydın takip numarası, müşteri, cihaz ve fiziksel kabul bilgilerini A4 belgeye aktarır. Teslim kaydedildikten sonra **Teslim fişi PDF** ile son onarım, son onarıma ait kalite kontrolü ve varsa garanti bitişi de belgede yer alır. Dosyayı kaydedeceğin yer Windows kaydetme penceresinden seçilir.

İncelenen kayıtta yapılan işlemi **Onarım notu** alanına yazıp **Onarımı tamamla** düğmesine bas. **Kalite kontrol** ekranındaki her adım için bir sonuç seç ve kontrolü kaydet. Bir adım başarısızsa bulguyu yaz ve **Atölyeye geri al** ile yeni onarıma başla. Her onarımın notu ve testleri kalite ekranındaki geçmişte görünür. Son onarımın kontrolü başarılıysa **Teslim et** ile işlemi doğrula.

**Kayıt detayı → Kaydı kapat** ile uygun durumdaki işi gerekçeli olarak iptal et veya onarılamaz olarak işaretle. İşin açık parça rezervasyonları aynı anda çözülür. Kullanılmış parçalar kayıtta kalır. Kayıt yeniden açıldığında **Kapanış notu** gerekçeyi gösterir.

**Yeni kayıt** sekmesinde bir cihaz seçip model ve seri numarasını düzenleyebilirsin. **Cihazı sil** işlemi, servis geçmişi bulunmayan cihazlarda onay alarak uygulanır.

Bir servis kaydını seçip **İş emri** sekmesini aç. Teknisyen ekle veya seç. Önceliği, isteğe bağlı hedef tarihi ve teşhis notunu kaydet. Geciken onarımlar, hedef tarihi geçmiş ve onarımı tamamlanmamış kayıtları içerir.

Kaydedilmiş iş emrinde **Teklifler** bölümünü aç. Parça ve işçilik kalemlerini ekle. Adet ve birim fiyattan hesaplanan toplamı kontrol edip teklifi kaydet. Müşteri yanıtını **Onayı kaydet** veya **Reddi kaydet** ile işle. Geçmiş sürümleri listeden açabilir, son teklifin kararı kaydedildikten sonra yeni sürüm hazırlayabilirsin. Teklif varsa onarımın tamamlanması için son sürüm onaylı olmalıdır.

**Parça stoku** ekranında benzersiz kodla parça ekle ve stok girişi yap. Kaydedilmiş iş emrindeki **Parçalar** ekranında kullanılabilir stoktan parça ayır, ayrılan parçayı kullan veya rezervasyonu çöz. İş emri açıkken kullanılan parça stoğa iade edilebilir. Onarımı tamamlamadan önce kalan rezervasyonları çöz veya kullan. Bir parça seçildiğinde son 100 hareketi, iş emri ekranında ise o işe ayrılan ve kullanılan adetleri görebilirsin.

Stok kataloğunda bir parça seçip **İkmal eşiği** gir. Kullanılabilir adet, fiziksel stoktan ayrılan adedin düşülmesiyle hesaplanır. Kullanılabilir adet eşiğe ulaşırsa **Yalnız kritik stok** filtresi parçayı listeler. Takibi kaldırmak için eşik penceresindeki seçimi kapat.

Kayıt detayındaki **Cihaz geçmişi** bölümünde önceki servis kayıtlarını ve onarım notlarını incele. Teslim edilmiş bir onarım için garanti bitiş gününü kaydet. Daha sonraki bir kabulde uygun önceki onarımı seçip gerekçesiyle garanti bağlantısı kur.

İş emrinde arıza kategorisi seçersen **Raporlar** ekranı kabulleri cihaz modeli ve kategoriye göre gruplar. Tekrar sayısı, aynı cihaz ve kategoride kabulden önce teslim edilmiş bir onarım bulunan kayıtları içerir. Alt liste önceki onarımın takip numarasını gösterir. Açık ve geciken işler güncel duruma, teslim sayısı ve ortalama teslim süresi seçili dönemdeki teslimlere göre hesaplanır.

## Yerel AI özeti

Ollama çalışırken `gemma3:4b` modelini hazır bulundur. Model yoksa `ollama pull gemma3:4b` ile indirilebilir. Bir servis kaydının detayında **AI özeti** düğmesine bas. Yerel model yalnızca şikâyet ve onarım notunu alır. Rapor ve canlı demo için sentetik kayıt kullan ve modelin özetini kontrol et. [Ollama Windows belgeleri](https://docs.ollama.com/windows)

**Raporlar** ekranında önceki onarım numarası bulunan bir kayıt seçip **Tekrarı AI ile incele** düğmesine bas. Yerel model seçili iki kaydın teknik notlarını karşılaştırır ve doğrulanabilecek kontroller önerir. Ekran kaynak takip numaralarını gösterir. Rapor, model çalışmadığında da görüntülenebilir.

## Kişisel kurulum paketi (Windows)

Proje klasöründe PowerShell ile `powershell -ExecutionPolicy Bypass -File .\packaging\windows\Build-Package.ps1` çalıştırılır. Betik uygulamayı .NET çalışma zamanıyla birlikte yayınlar ve `%LOCALAPPDATA%\RepairTwin-kurulum-paketi\RepairTwin-kurulum-<commit>.zip` dosyasını üretir (OneDrive dışında; paket buluta eşitlenmez). Zip açılıp içindeki `Install.ps1` çalıştırılınca uygulama yönetici izni gerekmeden `%LOCALAPPDATA%\Programs\RepairTwin` klasörüne kurulur ve Başlat menüsüne kısayol eklenir. Kaldırma için kurulum klasöründeki `Uninstall.ps1` kullanılır; yerel veriler korunur.

Paket DevExpress deneme sürümü dosyalarını içerir. Deneme lisansıyla dağıtım yasak olduğundan paket yalnız geliştirme bilgisayarında kalır; GitHub'a konmaz ve paylaşılmaz. Pakette parola, lisans anahtarı veya gerçek veri yoktur.

