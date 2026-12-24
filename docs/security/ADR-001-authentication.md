# ADR-001 · Personel kimlik doğrulaması ve oturumlar

**Durum:** Kabul edildi, 16 Aralık 2026. 1. ve 2. dilim uygulandı (2. dilimin Windows GUI smoke'u bekliyor); 3. dilimin giriş hız sınırı ve denetim kaydı 17 Aralık'ta API'de uygulandı; 3. dilimin kalanı planlı.
**Kapsam:** Merkezî PostgreSQL API'si ve WinForms merkezî pilot istemcisi. Akademik SQLite masaüstü profili kimlik doğrulama kullanmaz ve bu karardan etkilenmez.

## Bağlam

Bugünkü merkezî pilot yalnızca sentetik demo içindir:

| Konu | Bugünkü durum | Risk |
| --- | --- | --- |
| Kimlik | API her açılışta personel başına rastgele 256 bit anahtar üretir ve konsola yazar. Parola yoktur. | Konsol çıktısı, ekran paylaşımı veya günlükle anahtar sızar. Kişiyi kanıtlayan bir giriş yoktur. |
| Oturum ömrü | Anahtar API kapanana kadar geçerlidir. İptal ve süre yoktur. | Çalınan anahtar sınırsız kullanılır. |
| Saklama | Anahtarlar düz metin olarak bellektedir. | Bellek dökümüyle sızma. |
| Kaba kuvvet | Deneme sınırı yoktur. | Anahtar uzayı büyük olduğu için bugün düşük; parola gelince yüksek. |
| Taşıma | Yalnız `http://127.0.0.1`. TLS yoktur. | Tek makinede kabul edilebilir, ağa açıldığında kabul edilemez. |
| Yetki | Her istekte PostgreSQL'deki aktif üyelik ve rol izni denetlenir. | İyi durumda. Bu karar yetki modelini değiştirmez. |

## Karar

1. **Parola özeti.** Parolalar yalnızca ASP.NET Core'un `PasswordHasher` sınıfıyla (PBKDF2-HMAC-SHA512, tuzlu, sürümlü biçim) özetlenerek `staff_credentials` tablosunda saklanır. Düz parola hiçbir tabloya, günlüğe veya yanıta yazılmaz. Uzunluk 12–128 karakterdir. Eski biçimdeki özet başarılı girişte yeniden özetlenir.
2. **Opak, süreli ve iptal edilebilir oturum.** Başarılı giriş 256 bit rastgele bir anahtar döndürür. Veritabanında anahtarın kendisi değil SHA-256 özeti tutulur. Oturum tek bir şirket, şube ve personel üyeliğine bağlıdır ve 8 saat sonra sona erer. Çıkış oturumu hemen iptal eder. Üyelik pasife alınınca oturum kendiliğinden geçersiz olur. JWT seçilmedi: iptal ve üyelik denetimi zaten her istekte veritabanına gittiği için durumsuz anahtar bir kazanç sağlamaz, iptali ise zorlaştırır.
3. **Şube bağlama.** Oturum anahtarı yalnızca açıldığı şirket ve şubenin adreslerinde geçerlidir. Aynı kişinin başka şubedeki üyeliği için ayrı giriş gerekir.
4. **Kaba kuvvete karşı kilit.** Art arda 5 hatalı parola hesabı 15 dakika kilitler. Bilinmeyen kullanıcı, yanlış parola, pasif üyelik ve kilitli hesap aynı `401` yanıtını alır. Bilinmeyen kullanıcıda da özet doğrulaması çalıştırılır; böylece yanıt süresi kullanıcı varlığını ele vermez.
5. **Parola atama.** İlk sürümde parola yalnızca sunucu üzerinde çalışan yönetici komutuyla atanır. Komut parolayı maskeli olarak okur; komut satırı argümanı olarak almaz.
6. **Geriye dönük uyumluluk.** Sentetik demo anahtarları 2. dilim tamamlanana kadar eski davranışlarıyla çalışmaya devam eder: şube bağlama yalnızca yeni personel oturumlarına uygulanır, demo anahtarı personelin etkin üyeliği olan her şubede geçerli kalır. Böylece 21 Aralık akademik demosu ve mevcut 161 test bozulmaz.

## Dilimler

| Dilim | İçerik | Kabul |
| --- | --- | --- |
| 1 · API | `022_staff_credentials.sql`; `POST /api/auth/sessions` (giriş), `DELETE /api/auth/sessions/current` (çıkış); oturum anahtarıyla kimlik doğrulama; kilit; yönetici parola komutu | Olumlu ve olumsuz HTTP testleri; mevcut testlerin hepsi geçer |
| 2 · Masaüstü (17 Aralık 2026'da uygulandı) | WinForms merkezî pilotta kullanıcı adı ve parola ile giriş; anahtar yalnızca bellekte; çıkışta iptal; demo anahtarlarının konsola yazılmasının varsayılan olarak kapatılması | Windows smoke; anahtar hiçbir çıktıda görünmez |
| 3 · Taşıma ve yönetim | Kestrel üzerinde TLS ve yalnız HTTPS istemci; kullanıcı ve rol yönetim ekranı; parola değiştirme; giriş denemeleri için hız sınırı ve denetim kaydı | Ağdaki ikinci makineden HTTPS ile çalışan pilot |

**3. dilimden öne alınan parça (17 Aralık 2026).** Giriş denemeleri için hız sınırı ve denetim kaydı API'de uygulandı; masaüstüne ve TLS'ye bağlı olmadığı için 3. dilimin kalanından önce yapıldı. `023_staff_auth_events.sql` her giriş denemesini (`sign_in_succeeded`, `sign_in_rejected`, `account_locked`) ve gerçek çıkışı (`signed_out`) zaman, şirket, şube, denenen personel kodu ve istemci adresiyle yazar; parola ve anahtar yazılmaz. İstemciye dönen yanıt değişmedi: ret nedeni yalnız kayıtta ayrışır. `POST /api/auth/sessions` istemci adresi başına dakikada 20 denemeyle sınırlıdır; aşılırsa `429` ve `Retry-After` döner. Sayaçlar süreç içidir; vekil sunucu arkasında gerçek istemci adresi iletilmeden çalıştırılmamalıdır. TLS, yönetim ekranı ve parola değiştirme 3. dilimde kalır.

**3. dilimden ikinci parça: TLS (24 Aralık 2026).** API varsayılan olarak yine yalnız `http://127.0.0.1` üzerinde, rastgele portta açılır. `REPAIRTWIN_API_LISTEN` (`IP:port`) verilirse o adreste dinler; geri döngü dışındaki her adres yalnızca `REPAIRTWIN_API_CERT` ile verilen PFX sertifikasıyla, TLS 1.2/1.3 üzerinden açılır. Sertifikasız ağ dinleyicisi başlatılmaz. Sertifika parolası yalnız `REPAIRTWIN_API_CERT_PASSWORD` ortam değişkeninden okunur. Masaüstü istemcisi `http://127.0.0.1:port` veya `https://sunucu-adı[:port]` kabul eder; ağ üzerinden düz HTTP ve IP adresli HTTPS reddedilir (sertifika adı doğrulanabilsin diye). Sertifika Windows güven deposuyla doğrulanır; doğrulamayı atlayan bir seçenek yoktur. Kendinden imzalı pilot sertifikası istemci bilgisayarın güvenilen kök deposuna elle eklenmelidir. Kalan: vekil sunucu arkasında istemci adresi iletimi, kullanıcı/rol yönetim ekranı ve parola değiştirme.

## Sonuçlar

- Her kimlik doğrulaması bir PostgreSQL sorgusu ekler. Mevcut yetki denetimleri zaten istek başına sorgu yaptığı için ek yük kabul edilebilir. Gerekirse kısa ömürlü önbellek sonra eklenir.
- Kilit, saldırganın bir hesabı geçici olarak kilitlemesine izin verir. Bu, parola tahminine karşı bilinçli olarak kabul edilen bir dengedir. IP tabanlı hız sınırı (17 Aralık) aynı adresten çok hesaba yayılan denemeleri yavaşlatır, ancak dağıtık denemelere karşı kilidin yerini tutmaz.
- 2. dilimle birlikte sentetik demo anahtarları konsola yalnızca API `--demo-tokens` bayrağıyla yazılır; masaüstü onları yalnızca `--demo-token` bayrağıyla kabul eder. Varsayılan giriş personel parolasıdır.
