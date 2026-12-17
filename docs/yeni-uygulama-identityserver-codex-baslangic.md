# Yeni uygulama — IdentityServer SSO için Codex başlangıç notu

Tarih: 20 Kasım 2026

Bu dosyayı entegrasyon yapılacak uygulamanın deposuna taşı ve yeni Codex sohbetine bağlam olarak ver. Dosya bir geliştirme hedefidir; aşağıdaki ayarların uygulanmış olduğunu varsayma.

## Codex'e başlangıç talimatı

Bu uygulamanın kendi login ekranı var ve henüz IdentityServer client kaydı yok. Uygulamayı mevcut ADASO IdentityServer'a bağlamak istiyorum. Önce bu deponun AGENTS.md talimatlarını, Git durumunu, teknoloji/sürümünü ve mevcut kimlik doğrulama, kullanıcı, rol, oturum ve logout akışını incele. Mevcut değişiklikleri koru. Aşağıdaki bağlamla uygulamaya özgü entegrasyonu hazırla; bilmediğin ClientId, URL, kullanıcı eşlemesi veya sır değerlerini uydurma.

Mevcut login ekranını ve kullanıcı kayıtlarını incelemeden silme veya devre dışı bırakma. Yerel girişin geçiş süresince korunup korunmayacağını ve merkezi giriş sonrası mevcut kullanıcı verilerine nasıl erişileceğini netleştir. Geliştirmeyi bu uygulamada yap; başka depolarda ve canlı IdentityServer yönetiminde gereken işleri ayrıca listele. Bu dosya tek başına canlı yayın veya canlı kayıt değişikliği talimatı değildir.

## Doğrulanmış bağlam

- IdentityServer adresi: `https://authserver.adasoportal.com/`.
- Yönetim uygulaması: `https://authserverui.adasoportal.com/`.
- ADASO360 ve adaso.org.tr aynı IdentityServer'a bağlı.
- Kullanıcı ADASO360'a giriş yaptıktan sonra aynı tarayıcı profilinde `https://www.adaso.org.tr/Admin/admin/login` adresine gidince tekrar parola sorulmadan giriş yapıldığını doğruladı.
- ADASO360 client yönetim kayıt numarası: `1017`; adaso.org.tr kayıt numarası: `14`. Bunlar veritabanı kayıt numaralarıdır, gerçek `ClientId` değerleri değildir.
- Bu yeni uygulama için ayrı client kaydı gereklidir. Yukarıdaki client kimliklerini kopyalama.
- Eski notlarda adaso.org.tr entegrasyonu ertelenmiş yazabilir; kullanıcının yukarıdaki SSO doğrulaması daha güncel bilgidir.

## Amaçlanan kullanıcı deneyimi

1. Kullanıcı ADASO360'a IdentityServer üzerinden giriş yapar.
2. ADASO360 → Uygulamalarım ekranında yalnızca yetkili olduğu uygulamaların kartları görünür.
3. Yeni uygulamanın kartı, uygulamanın korunan giriş adresine normal HTTPS bağlantısı verir.
4. Hedef uygulama IdentityServer'a OpenID Connect challenge gönderir.
5. Aynı tarayıcıdaki IdentityServer oturumu geçerliyse tekrar parola sorulmaz.
6. Hedef uygulama kimliği ve proje/rol yetkilerini doğrular, kendi oturumunu oluşturur.

URL üzerinden token, parola veya kullanıcı kimliği taşıyarak giriş yaptırma. Uygulamalar arasında cookie kopyalama/paylaştırma gerekmiyor.

## Projeden bulunacak veya kullanıcıdan alınacak bilgiler

| Bilgi | Değer |
| --- | --- |
| Uygulama adı ve depo yolu | Belirlenecek |
| Teknoloji ve sürüm | Depodan incelenecek |
| Local/test/production adresleri | Belirlenecek |
| Mevcut login ve logout endpoint'leri | Depodan incelenecek |
| Giriş sonrası korunan hedef adres | Belirlenecek |
| Her ortamın gerçek ClientId değeri | Yeni kayıtta belirlenecek |
| Projects kaydı / claim'de kontrol edilecek proje değeri | Belirlenecek |
| Mevcut kullanıcı tablosu ve ilişkili iş verileri | Depodan incelenecek |
| Yerel giriş korunacak mı? | Geçiş tasarımında netleştirilecek |

Secret'ı sohbete veya belgeye yazdırma; geliştirmede user-secrets veya eşdeğeri, yayında güvenli ortam yapılandırması kullan.

## IdentityServer tarafındaki hazırlık

- Local/test ve production için ayrı client kayıtları hazırla.
- Sunucu taraflı web uygulamasında Authorization Code + PKCE kullan. Teknoloji farklıysa uygun istemci türünü belirle; tarayıcıda çalışan public client içine secret koyma.
- Redirect URI ve logout callback adreslerini gerçek uygulama adresleriyle birebir eşleştir. ASP.NET Core OIDC için yaygın yollar `/signin-oidc` ve `/signout-callback-oidc`; uygulamanın yapılandırmasını esas al.
- Gerekli scope'lar: `openid`, `profile`, `userprojects`; ihtiyaç varsa `email`, `Roles` ve API scope'ları.
- Birinci taraf SSO için `RequireConsent = false` ve ilgili client'ta PKCE ayarlarını kontrol et.
- API/token yenileme gereksinimi yoksa sırf uzun süre giriş açık kalsın diye `offline_access` veya refresh token ekleme.
- Client'ın izinli scope'larıyla IdentityResource/claim eşleştirmelerini birlikte doğrula.
- Projects kaydını oluştur/eşleştir ve test kullanıcısına proje, gerekiyorsa proje rolü ata.
- ClientId ile proje adı aynı olmak zorunda değildir; hangi değerin `userprojects` içinde geldiğini doğrula ve açıkça eşleştir.

## Mevcut kullanıcılarla eşleştirme

Bu uygulamanın kendi kullanıcıları ve bu kullanıcılara bağlı verileri olabilir. Merkezi girişten sonra mevcut kullanıcı ID'sine bağlı veriler kaybolmamalı veya başka kullanıcıya bağlanmamalı.

- IdentityServer kimliğini doğrulanmış `issuer + sub` üzerinden kalıcı yerel kullanıcı eşlemesiyle ilişkilendir.
- E-posta ya da görünen ad benzerliğine dayanarak sessizce hesap birleştirme.
- Mevcut hesapların eşleştirilmesi, eşleşmeyen kullanıcıların davranışı ve yeni kullanıcı oluşturma politikasını belirle.
- IdentityServer proje/rol yetkileri ile yerel iş yetkilerinin ilişkisini açıkça tanımla; varsayılan yönetici yetkisi verme.

## Uygulama tarafındaki çalışma

- Mevcut authentication scheme'lerini ve cookie isimlerini incele; yeni OIDC akışını çakışmadan ekle.
- ASP.NET Core ise Cookie + OpenID Connect ve doğru middleware sırasını kullan: routing → authentication → authorization → endpoint'ler.
- OIDC issuer, imza, audience, state ve nonce doğrulamalarını standart kütüphaneye bırak; doğrulamaları kapatma.
- Korunan ekranlara ve endpoint'lere authentication ile proje/rol policy kontrolü uygula.
- Giriş dönüşünde yalnızca güvenli yerel return URL'lerine izin ver.
- `userprojects` claim'inin gerçek JSON yapısını incele; bozuk veya eksik claim durumunda erişimi reddet.
- Önceki incelemelerde proje rolleri `userprojects` JSON'u içinde bulunuyordu; bağımsız `userprojectsrole` claim'inin üretildiğini varsayma.
- Kimliği doğrulanmış ama proje yetkisi olmayan kullanıcıya erişim reddi göster; tekrar tekrar login yönlendirmesi yapma.

## Uygulamalarım kartı ve yetki kuralı

**Kullanıcının `userprojects` claim'inde bu uygulama yoksa ADASO360 Uygulamalarım ekranında uygulamanın simgesi/kartı gösterilmeyecek.**

Kart görünürlüğü tek başına yetkilendirme değildir. Kullanıcı hedef uygulama adresini elle açsa da uygulama kendi proje ve rol yetkisini kontrol edecek. Kart adresi güvenilir uygulama kataloğundan gelecek.

ADASO360 farklı depodur; bu yeni projedeki geliştirmeye ek olarak gerekli katalog/kart değişikliğini ayrı teslim işi olarak belirt.

## Oturum süresi hedefi

Kullanıcının hedefi aynı bilgisayarda, aynı tarayıcı profilinde yaklaşık 30 gün tekrar parola girmeden kullanmak ve süre dolduğunda yeniden giriş istemektir. Bunun sabit 30 günlük üst sınır mı yoksa kullanıldıkça uzayan süre mi olacağını uygulamadan önce kesinleştir.

- IdentityServer SSO cookie'si, hedef uygulamanın cookie'si ve API token süreleri birbirinden farklıdır.
- Önceki sohbette IdentityServer “Beni hatırla” süresi 30 gün olarak görülmüştü; güncel kodu ve çalışan ortamı yeniden doğrula.
- Tarayıcı kapandıktan sonra devam etmesi için uygun persistent cookie ayarı gerekir; yalnızca `ExpireTimeSpan` yeterli değildir.
- Sabit üst sınır istenirse sliding yenilemenin bu sınırı uzatmamasını sağla. Hedef uygulamaya sonradan girişin yeni bir 30 günlük pencere açması da merkezi son tarihi aşmamalı.
- Yalnızca Client tablosundaki token sürelerini değiştirmek web oturumunu sonlandırmaz. Access token'ı 30 gün yapma.
- IdentityServer oturumunun bitmesi mevcut uygulama cookie'sini otomatik silmez. Kesin merkezi bitiş için son tarih/oturum doğrulama davranışını tasarla ve test et.
- Sürenin dolması normalde bir sonraki korunan istekte fark edilir; açık sayfanın kendiliğinden kapanacağını vaat etme.
- Uzun oturumlarda proje yetkisi kaldırıldığında bunun ne kadar sürede etkili olacağını tanımla; eski claim'lerin 30 gün kontrolsüz kalmasına dayanma.

## Logout

Uygulamadan çıkış ile tüm uygulamalardan merkezi çıkış farklıdır. Yerel cookie'nin temizlenmesi IdentityServer oturumunu bitirmez; IdentityServer çıkışı da diğer uygulamaların cookie'lerini tek başına temizlemez. Beklenen çıkış davranışını belirle; gerekiyorsa desteklenen front-channel/back-channel logout ve oturum doğrulamasını ayrıca uygula. `PostLogoutRedirectUri` tek başına merkezi logout sağlamaz.

## Kabul kontrolleri

- Oturum yokken hedef uygulama merkezi girişe yönleniyor.
- ADASO360'ta oturum açmış yetkili kullanıcı hedefe parola sorulmadan girebiliyor.
- Yetkisiz kullanıcı kartı göremiyor; doğrudan URL/API erişimi de reddediliyor.
- Merkezi kullanıcı doğru yerel hesap ve iş verileriyle eşleşiyor.
- Korunması kararlaştırılan mevcut login akışı çalışıyor.
- Tarayıcıyı kapatıp açma, oturum son tarihi ve logout davranışı kararlaştırılan kurala uyuyor.
- Süre dolunca sessiz SSO ile sınırsız yeni oturum açılmıyor.
- Proje/rol kaldırılması belirlenen süre içinde etkili oluyor.
- Geçersiz callback, başarısız giriş ve erişim reddi yönlendirme döngüsü oluşturmuyor.
- İlgili derleme ve testler geçiyor; canlı ortamda henüz denenmeyen adımlar açıkça belirtiliyor.

## Codex'ten beklenen teslim

Mevcut akışın kısa özeti, uygulanan değişiklikler, IdentityServer'da oluşturulacak kayıtların secretsız ayar listesi, ADASO360 kartı için gereken bilgiler, doğrulama sonuçları ve tamamlanmamış dış bağımlılıklar. Mevcut projeden doğrulanmayan varsayımları ayrıca belirt.
