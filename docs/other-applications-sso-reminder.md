# ADASO360 dışı uygulamaları SSO'ya bağlama notu

## Mevcut karar

ADASO360 içindeki ADASO CRM ekranları aynı uygulamanın controller'larıdır.
Bu ekranların erişimi ADASO360 içinde `[Authorize]` ve gerekli rol/policy
kontrolleriyle yönetilecektir; CRM için ayrı bir IdentityServer client'ı veya
uygulamalar arası yönlendirme gerekmez.

`adaso.org.tr` SSO çalışması şu aşamada ertelenmiştir. Dışarıdaki diğer
uygulamalar için de aşağıdaki işlemler, uygulama SSO'ya dahil edilmek
istendiğinde yapılacaktır.

## Hedef akış

1. Kullanıcı ADASO360'a IdentityServer üzerinden giriş yapar.
2. ADASO360, kullanıcının `userprojects` claim'indeki proje atamalarına göre
   erişebileceği dış uygulamaların kartlarını gösterir.
3. Kullanıcı karttan hedef uygulamanın korunan adresine gider.
4. Hedef uygulama kendi OpenID Connect challenge'ını IdentityServer'a yapar.
5. IdentityServer'da oturum zaten açıksa kullanıcıya yeniden parola sorulmadan
   hedef uygulamaya dönülür.
6. Hedef uygulama kendi proje/rol yetkisini tekrar doğrular.

ADASO360 hedef uygulamaya access token, refresh token, kullanıcı ID'si veya
parola göndermez. Kart yalnızca güvenilir HTTPS adresine yönlendirir.

## Yeni bir dış uygulama için yapılacaklar

### 1. IdentityServer kaydı

IdentityServer yönetiminden uygulama için ayrı bir `SystemClients` kaydı açılır:

- Benzersiz `ClientId`
- Uygulamanın gerçek `RedirectUris` değeri (`/signin-oidc` dahil)
- Gerçek `PostLogoutRedirectUris` değeri (`/signout-callback-oidc` dahil)
- Uygun grant type: tercihen `authorization_code`
- `RequirePkce = true`
- Gerekli client secret (kaynak kodda değil, secret store/environment üzerinden)
- İzinli scope'lar: en az `openid`, `profile`, `Roles`, `userprojects`
- Gerekliyse uygulamanın API scope'ları

URI'ler IdentityServer'da birebir eşleşir; test ve production kayıtları ayrı
tanımlanmalıdır.

### 2. Kullanıcıya proje atama

- `Projects` tablosunda hedef uygulamanın proje kaydını oluşturun.
- Uygulamaya erişecek kullanıcıya bu projeyi ve gerekiyorsa proje rollerini
  atayın.
- IdentityServer, bu bilgiyi kullanıcının `userprojects` claim'ine ekler.

### 3. Hedef uygulamanın ayarları

Hedef uygulama Cookie + OpenID Connect kullanmalıdır:

- `Authority`: IdentityServer adresi
- `ClientId` ve secret: ilgili ortamın client kaydı
- Akış: Authorization Code + PKCE
- Scope'lar: `openid`, `profile`, `Roles`, `userprojects` ve gerekliyse API
  scope'ları
- `UseAuthentication()` çağrısı `UseAuthorization()` çağrısından önce olmalı
- Korunan başlangıç endpoint'i `[Authorize]` veya uygulamanın policy'siyle
  korunmalı

Uygulama, `userprojects` claim'inde kendi proje adı bulunmadan erişim
vermemelidir. ADASO360 kartının gizlenmesi güvenlik kontrolü değildir.

### 4. ADASO360 kartı

ADASO360 tarafında uygulama, yalnızca kullanıcının `userprojects` claim'inde
ilgili proje varsa gösterilir. Kartın adresi sabit ve güvenilir bir uygulama
kataloğundan alınmalıdır; URL claim veya query string'den türetilmemelidir.

## Test kontrol listesi

- Projesi atanmış kullanıcı ADASO360'ta uygulama kartını görüyor mu?
- Karta tıklayınca IdentityServer yeniden login formu göstermeden hedefe
  dönüyor mu?
- Hedef uygulamada `userprojects` ve rol policy'leri doğru çalışıyor mu?
- Projesi olmayan kullanıcı kartı göremiyor ve hedef URL'ye doğrudan gittiğinde
  erişimi reddediliyor mu?
- Token, kullanıcı bilgisi veya parola URL üzerinden taşınmıyor mu?

## Logout notu

Bir uygulamadan çıkış yapmak diğer uygulamaların yerel cookie'lerini otomatik
olarak silmez. Tüm uygulamalarda merkezi çıkış istenirse front-channel veya
back-channel logout ayrıca planlanmalıdır.

## İlgili mevcut notlar

- `docs/adaso360-sso-development.md`: ADASO360 ile adaso.org.tr arasındaki
  ayrıntılı örnek akış.
- `docs/adaso.org.tr-sso-handoff.md`: adaso.org.tr için ertelenen entegrasyon
  ve kabul testleri.
