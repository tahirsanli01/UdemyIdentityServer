# ADASO360 -> adaso.org.tr SSO uygulama notu

## Hedef

Kullanıcı ADASO360'a bir kez giriş yaptıktan sonra, `userprojects` claim'inde
`www.adaso.org.tr` yetkisi varsa uygulama kartını görmeli ve karta tıkladığında
adaso.org.tr yönetim paneline kullanıcı adı/parola tekrar sorulmadan girmelidir.

Bu geçişte ADASO360 token, kullanıcı adı, kullanıcı ID'si veya parola taşımaz.
ADASO360 yalnızca adaso.org.tr'nin korunan yönetim adresine HTTPS yönlendirmesi
yapar. Kimlik doğrulama, adaso.org.tr ile IdentityServer arasındaki standart
OpenID Connect Authorization Code akışıyla tamamlanır.

## Mevcut kimlikler

- Production client: `www.adaso.org.tr-Project`
- Development/test client: `www.adaso.org.tr-Test-Project`
- Yetki kontrolünde kullanılan proje adı: `www.adaso.org.tr`
- IdentityServer authority: `https://authserver.adasoportal.com/`
- Mevcut yerel login yolu: `https://www.adaso.org.tr/Admin/admin/login`

Client ID ile proje adı farklı kavramlardır. Bu sistemde erişim izni mevcut
`userprojects` claim'indeki `UserProjects == "www.adaso.org.tr"` değeriyle
kontrol edilmektedir. Client kaydı ise OIDC protokolünde uygulamayı tanımlar.

## IdentityServer client ayarları

Production ve test client kayıtları ayrı tutulmalıdır. Production kaydında:

| Alan | Değer / karar |
| --- | --- |
| `ClientId` | `www.adaso.org.tr-Project` |
| `AllowedGrantTypes` | `authorization_code` |
| `RequirePkce` | `true` |
| `ClientSecrets` | Güvenli yapılandırmada tutulan production secret |
| `RedirectUris` | Uygulamadaki gerçek callback path'iyle birebir eşleşmeli |
| `PostLogoutRedirectUris` | Uygulamadaki gerçek logout callback path'iyle birebir eşleşmeli |
| `RequireConsent` | `false` |
| `AccessTokenLifetime` | Başlangıç için `3600` saniye |
| `AllowOfflineAccess` | Refresh token kullanılacaksa `true` |
| `AbsoluteRefreshTokenLifetime` | Mevcut politika korunacaksa 30 gün (`2592000`) |

Önerilen production callback'leri, uygulama kök path'inde çalışıyorsa:

```text
https://www.adaso.org.tr/signin-oidc
https://www.adaso.org.tr/signout-callback-oidc
```

Uygulama `/Admin` altında bir PathBase ile yayınlanıyorsa callback adresleri
buna göre değişebilir. Kesin değer deployment/IIS yapılandırması görülerek
belirlenmelidir. IdentityServer kayıtları birebir URI eşleşmesi yapar.

Client için izin verilmesi gereken temel scope'lar:

```text
openid
profile
email
Roles
userprojects
```

İhtiyaca göre aşağıdakiler korunabilir:

```text
api1.read
offline_access
CountryAndCity
OId
```

`userprojectsrole` şu an ayrı bir claim olarak üretilmiyorsa istenmemelidir.
Proje rolleri mevcut `userprojects` JSON'u içinde `UserProjectRole` alanında
gelmektedir. Ayrı claim isteniyorsa önce IdentityServer profile service'in bu
claim'i açıkça üretmesi gerekir.

## adaso.org.tr WebUI değişiklikleri

### Authentication yapılandırması

Mevcut Cookie + OpenID Connect yapılandırması korunmalı, fakat hybrid akıştan
Authorization Code + PKCE akışına geçilmelidir:

```csharp
.AddOpenIdConnect("oidc", opts =>
{
    opts.SignInScheme = "Cookies";
    opts.Authority = "https://authserver.adasoportal.com/";
    opts.ClientId = builder.Environment.IsDevelopment()
        ? "www.adaso.org.tr-Test-Project"
        : "www.adaso.org.tr-Project";

    opts.ClientSecret = builder.Configuration["Authentication:Oidc:ClientSecret"];
    opts.ResponseType = "code";
    opts.UsePkce = true;
    opts.GetClaimsFromUserInfoEndpoint = true;
    opts.SaveTokens = true;

    opts.Scope.Add("openid");
    opts.Scope.Add("profile");
    opts.Scope.Add("email");
    opts.Scope.Add("Roles");
    opts.Scope.Add("userprojects");

    opts.ClaimActions.MapUniqueJsonKey("userprojects", "userprojects");
    opts.ClaimActions.MapUniqueJsonKey("role", "role");
    opts.TokenValidationParameters.RoleClaimType = "role";
});
```

`openid` ve `profile` scope'larının açık biçimde eklenmesi tavsiye edilir.
Framework varsayılanlarına güvenmek yerine gereken scope'lar görünür olur.

### Cookie süresi

İlk SSO testi tamamlandıktan sonra web uygulamasının yerel oturum politikası
ayrıca belirlenmelidir. Örnek yedi günlük kayan oturum:

```csharp
.AddCookie("Cookies", opts =>
{
    opts.AccessDeniedPath = "/Home/AccessDenied";
    opts.ExpireTimeSpan = TimeSpan.FromDays(7);
    opts.SlidingExpiration = true;
});
```

ASP.NET Session'ın `IdleTimeout = 30 dakika` olması authentication cookie'sinin
ömrüyle aynı şey değildir. Session verileri 30 dakika sonra kaybolabilirken
kullanıcı kimliği cookie süresi boyunca doğrulanmış kalabilir.

### Yönetim panelini koruma

Yönetim panelinin giriş noktası aşağıdaki policy ile korunmalıdır:

```csharp
[Authorize(Policy = "ProjectAndRolePolicy")]
```

Policy'nin proje kontrolü:

```csharp
p.UserProjects.Equals("www.adaso.org.tr", StringComparison.OrdinalIgnoreCase)
```

olarak kalabilir. Global rol kontrolünde mevcut kodda hesaplanan
`hasGlobalRole` sonucu son dönüşte kullanılmalıdır:

```csharp
return hasGlobalRole && hasProject;
```

Mevcut kod önce global rol yoksa zaten `false` döndüğü için davranış bugün
doğrudur; birleşik dönüş ifadesi kuralı daha görünür kılar.

Yerel `/Admin/admin/login` action'ı kullanıcıya tekrar parola formu göstermek
yerine, kimliği doğrulanmamış istek için OIDC challenge başlatmalıdır:

```csharp
return Challenge(
    new AuthenticationProperties { RedirectUri = returnUrl ?? "/Admin" },
    "oidc");
```

Alternatif ve daha sade yaklaşım, yönetim başlangıç action'ını `[Authorize]`
ile korumak ve middleware'in challenge'ı otomatik başlatmasına izin vermektir.

## ADASO360 değişiklikleri

ADASO360 şu işleri yapmalıdır:

1. OIDC isteğinde `userprojects` scope'unu istemek.
2. `userprojects` claim'ini JSON liste olarak okumak.
3. Listede `www.adaso.org.tr` varsa ADASO uygulama kartını göstermek.
4. Kartı adaso.org.tr'nin `[Authorize]` ile korunan yönetim başlangıç adresine
   bağlamak.
5. URL'ye access token, refresh token veya kullanıcı bilgisi eklememek.

ADASO360'ın `Program.cs` dosyası, `userprojects` scope/claim eşlemesinin ve SSO
cookie ayarlarının doğru olduğunu doğrulamak için incelenmelidir. Uygulama
listesini üreten controller/service ve kartın bulunduğu view/component de
gereklidir.

## API katmanı

İlk hedef olan “ADASO360'tan adaso.org.tr yönetim paneline parolasız giriş”
için API katmanında değişiklik zorunlu değildir. WebUI kendi backend API'sine
yetkili istek gönderecekse mevcut bearer doğrulaması ayrıca değerlendirilir.

API için daha sonra doğrulanması gerekenler:

- Access token audience değeri gerçekten `resource_api1` olmalı.
- Korumalı endpoint'lerde `[Authorize]` bulunmalı.
- Gerekli endpoint'lerde `api1.read` gibi scope policy'si uygulanmalı.
- WebUI, API çağrısında access token'ı `Authorization: Bearer` başlığıyla
  göndermeli.

API'nin bearer doğrulaması web tarayıcısındaki SSO cookie'sinin yerine geçmez;
iki katmanın görevleri ayrıdır.

## İlk kabul testi

1. Test kullanıcısına `www.adaso.org.tr` projesini atayın.
2. ADASO360'a bu kullanıcıyla giriş yapın.
3. ADASO360'ta adaso.org.tr uygulama kartının göründüğünü doğrulayın.
4. Karta tıklayın.
5. IdentityServer login ekranı görünmeden yönetim paneline dönüldüğünü doğrulayın.
6. adaso.org.tr içinde kullanıcı ve `userprojects` claim'ini doğrulayın.
7. Proje atamasını kaldırarak aynı URL'ye doğrudan gidin; erişimin reddedildiğini
   doğrulayın.

## Mevcut production kullanıcılarını koruma

`/Admin/admin/login` action'ının `[Authorize]` ile korunması mevcut SSO davranışı
için uygundur. Kullanıcı kimliği yoksa action çalışmadan önce OIDC challenge
başlar; başarılı girişten sonra action kullanıcıyı
`/Admin/Sayfalar/Sayfalar` adresine yönlendirir.

Çalışan production client'ta yalnızca sunucu tarafındaki grant type'ı veya
yalnızca WebUI `ResponseType` değerini değiştirmek geçici giriş hatasına yol
açabilir. Güvenli geçiş sırası:

1. Önce `www.adaso.org.tr-Test-Project` ile `code + PKCE` akışını test et.
2. Callback, claim ve policy kontrollerini tamamla.
3. Production yayınında IdentityServer client kaydını ve WebUI ayarını aynı
   bakım/yayın penceresinde birlikte değiştir.
4. Başarılı giriş ve mevcut kullanıcı senaryosu doğrulanana kadar önceki sürüme
   geri dönüş paketini hazır tut.

Production client ve WebUI ayarları uyumlu kaldığı sürece mevcut kullanıcıların
`/Admin/admin/login` üzerinden giriş davranışı bozulmaz.

## Güvenlik notları

- Client secret kaynak kodda tutulmamalı; environment variable, user-secrets
  veya production secret store kullanılmalıdır.
- Mesajlarda veya kaynak kodda paylaşılmış production secret/parolalar sızmış
  kabul edilip değiştirilmelidir.
- Token'lar query string ile uygulamalar arasında taşınmamalıdır.
- Development ve production client secret'ları farklı olmalıdır.

## Merkezi logout

`PostLogoutRedirectUri`, yalnızca logout sonrasında dönüş adresini belirler.
Diğer uygulamaların yerel cookie'lerini tek başına temizlemez. Front-channel
veya back-channel logout, ya da session kontrolü ayrı bir çalışma olarak SSO
girişi doğrulandıktan sonra ele alınmalıdır.
