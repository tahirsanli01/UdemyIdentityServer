# ADASO360 SSO geliştirme notu

## Amaç

Kullanıcı ADASO360'a IdentityServer üzerinden giriş yaptıktan sonra kendisine
atanmış uygulamaları `userprojects` claim'ine göre görmelidir. Kullanıcı
`www.adaso.org.tr` kartına tıkladığında adaso.org.tr yönetim paneli tekrar
kullanıcı adı/parola sormadan açılmalıdır.

ADASO360 hedef uygulamaya token göndermez. Kart yalnızca hedef uygulamanın
HTTPS adresine gider; hedef uygulama kendi OpenID Connect challenge'ını
başlatır ve IdentityServer'daki mevcut SSO oturumundan yararlanır.

## İlgili üç uygulama

1. **IdentityServer**: Kullanıcıyı doğrular, client/scope kayıtlarını yönetir ve
   `userprojects` claim'ini üretir.
2. **ADASO360**: IdentityServer client'ıdır; kullanıcıya yetkili uygulama
   kartlarını gösterir.
3. **adaso.org.tr WebUI**: IdentityServer client'ıdır; kendi yönetim panelinde
   proje ve rol yetkisini yeniden kontrol eder.

## ADASO360 mevcut durum

Paylaşılan `Program.cs` içinde henüz Cookie/OpenID Connect authentication
yapılandırması yoktur. Ayrıca pipeline'da `UseAuthentication()` bulunmamaktadır.
Bu nedenle aşağıdaki yapı eklenecektir.

Gerekli namespace'ler:

```csharp
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;
using System.Text.Json;
```

## Önerilen ADASO360 authentication yapılandırması

Client kimlikleri ortam bazında belirlenmelidir. Buradaki isimler örnektir;
IdentityServer'daki gerçek ADASO360 client kayıtları esas alınmalıdır.

```csharp
builder.Services
    .AddAuthentication(options =>
    {
        options.DefaultScheme = "Cookies";
        options.DefaultChallengeScheme = "oidc";
    })
    .AddCookie("Cookies", options =>
    {
        options.AccessDeniedPath = "/Home/AccessDenied";
        options.ExpireTimeSpan = TimeSpan.FromDays(7);
        options.SlidingExpiration = true;
    })
    .AddOpenIdConnect("oidc", options =>
    {
        options.SignInScheme = "Cookies";
        options.Authority = builder.Configuration["Authentication:Oidc:Authority"];
        options.ClientId = builder.Configuration["Authentication:Oidc:ClientId"];
        options.ClientSecret = builder.Configuration["Authentication:Oidc:ClientSecret"];

        options.ResponseType = "code";
        options.UsePkce = true;
        options.GetClaimsFromUserInfoEndpoint = true;
        options.SaveTokens = true;

        options.Scope.Clear();
        options.Scope.Add("openid");
        options.Scope.Add("profile");
        options.Scope.Add("email");
        options.Scope.Add("Roles");
        options.Scope.Add("userprojects");

        options.ClaimActions.MapUniqueJsonKey("role", "role");
        options.ClaimActions.MapUniqueJsonKey("userprojects", "userprojects");

        options.TokenValidationParameters = new TokenValidationParameters
        {
            NameClaimType = "name",
            RoleClaimType = "role"
        };

        options.Events = new OpenIdConnectEvents
        {
            OnRemoteFailure = context =>
            {
                var message = context.Failure?.Message ?? "Bilinmeyen hata";
                context.Response.Redirect(
                    "/Home/Error?error=" + Uri.EscapeDataString(message));
                context.HandleResponse();
                return Task.CompletedTask;
            }
        };
    });
```

Client secret kaynak koda yazılmamalıdır. Yapılandırma anahtarları örneğin:

```json
{
  "Authentication": {
    "Oidc": {
      "Authority": "https://authserver.adasoportal.com/",
      "ClientId": "ADASO360-Project",
      "ClientSecret": "SECRET_STORE_UZERINDEN_VERILECEK"
    }
  }
}
```

Production secret bu dosyada tutulmamalı; environment variable veya kullanılan
secret store üzerinden verilmelidir.

## Middleware sırası

Paylaşılan mevcut `Program.cs` içindeki `UseEndpoints` bloğu kaldırılarak veya
yeniden düzenlenerek authentication/authorization middleware'leri endpoint
eşlemesinden önce çalıştırılmalıdır:

```csharp
app.UseStaticFiles();
app.UseRouting();

app.UseAuthentication();
app.UseAuthorization();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Home}/{id?}");

app.MapAreaControllerRoute(
    name: "panel",
    areaName: "Panel",
    pattern: "{area=Panel}/{controller=Home}/{action=Home}/{id?}");

app.MapRazorPages();
app.Run();
```

`UseAuthentication()` mutlaka `UseAuthorization()` öncesinde bulunmalıdır.

## ADASO360 giriş noktası

ADASO360'ın korunacak başlangıç action/controller'ına `[Authorize]` eklenir:

```csharp
[Authorize]
public IActionResult Home()
{
    return View();
}
```

Kullanıcı kimliği doğrulanmamışsa Cookie handler, varsayılan challenge şeması
olan `oidc` üzerinden IdentityServer'a gönderir.

## Yetkili uygulamaların modeli

IdentityServer'ın mevcut claim formatına uygun asgari DTO:

```csharp
public sealed class UserProjectClaim
{
    public string UserProjects { get; set; } = string.Empty;
    public List<string> UserProjectRole { get; set; } = [];
}
```

Uygulama kartı modeli:

```csharp
public sealed class AuthorizedApplication
{
    public string ProjectName { get; init; } = string.Empty;
    public string DisplayName { get; init; } = string.Empty;
    public string ApplicationUrl { get; init; } = string.Empty;
}
```

İlk testte güvenilir sunucu taraflı eşleme kullanılabilir:

```csharp
private static readonly IReadOnlyDictionary<string, AuthorizedApplication>
    ApplicationCatalog =
        new Dictionary<string, AuthorizedApplication>(StringComparer.OrdinalIgnoreCase)
        {
            ["www.adaso.org.tr"] = new()
            {
                ProjectName = "www.adaso.org.tr",
                DisplayName = "ADASO Web Yönetimi",
                ApplicationUrl = "https://www.adaso.org.tr/Admin/admin/login"
            }
        };
```

URL claim'den veya query string'den alınmamalıdır. İlk test tamamlandıktan sonra
uygulama kataloğu IdentityServer veritabanındaki güvenilir `Projects` kaydına
taşınabilir (`ApplicationUrl`, `IconUrl`, `IsActive`, `DisplayOrder`).

## `userprojects` claim'ini okuma

Claim tek bir JSON string olarak üretildiği için örnek okuma servisi:

```csharp
public static IReadOnlyList<UserProjectClaim> ReadProjects(ClaimsPrincipal user)
{
    var value = user.FindFirst("userprojects")?.Value;
    if (string.IsNullOrWhiteSpace(value))
        return [];

    try
    {
        return JsonSerializer.Deserialize<List<UserProjectClaim>>(
                   value,
                   new JsonSerializerOptions
                   {
                       PropertyNameCaseInsensitive = true
                   })
               ?? [];
    }
    catch (JsonException)
    {
        return [];
    }
}
```

Kullanıcının proje adları güvenilir katalogla kesiştirilerek gösterilir. Claim
içindeki bir değer doğrudan URL olarak kullanılmaz.

## Uygulama listesi action'ı

```csharp
[Authorize]
public IActionResult Applications()
{
    var projectNames = ReadProjects(User)
        .Select(x => x.UserProjects)
        .ToHashSet(StringComparer.OrdinalIgnoreCase);

    var applications = ApplicationCatalog
        .Where(x => projectNames.Contains(x.Key))
        .Select(x => x.Value)
        .ToList();

    return View(applications);
}
```

View'daki kart yalnızca normal bir HTTPS bağlantısıdır:

```cshtml
@foreach (var application in Model)
{
    <a href="@application.ApplicationUrl">@application.DisplayName</a>
}
```

ADASO360 yalnızca kart görünürlüğünü yönetir. Gerçek güvenlik kontrolü hedef
uygulamada da yapılır; adaso.org.tr `ProjectAndRolePolicy` kontrolünü korur.

## IdentityServer'da ADASO360 client kaydı

Gerçek değerler mevcut kayıt kontrol edilerek doldurulacaktır:

| Alan | Öneri |
| --- | --- |
| `ClientId` | Mevcut benzersiz ADASO360 client ID |
| `AllowedGrantTypes` | `authorization_code` |
| `RequirePkce` | `true` |
| `RedirectUris` | ADASO360 gerçek kökü + `/signin-oidc` |
| `PostLogoutRedirectUris` | ADASO360 gerçek kökü + `/signout-callback-oidc` |
| `RequireConsent` | `false` |
| `AccessTokenLifetime` | `3600` |
| `AllowOfflineAccess` | API/refresh ihtiyacına göre |

Temel allowed scope'lar:

```text
openid
profile
email
Roles
userprojects
```

## Güvenli yayın sırası

1. ADASO360 için test client kaydını doğrula veya oluştur.
2. Test callback URI'lerini kaydet.
3. Test kullanıcısına `www.adaso.org.tr` projesini ata.
4. ADASO360 authentication kodunu test ortamına yayınla.
5. Kullanıcı girişini ve `userprojects` claim'ini doğrula.
6. Uygulama kartının yalnızca yetkili kullanıcıda göründüğünü doğrula.
7. Karttan adaso.org.tr test ortamına şifresiz geçişi doğrula.
8. Yetkisiz kullanıcıyla doğrudan URL erişiminin reddedildiğini doğrula.
9. Production client ayarlarını ve uygulama değişikliğini aynı yayın penceresinde
   devreye al.

## Kabul kriterleri

- ADASO360 kimliği doğrulanmamış kullanıcıyı IdentityServer'a gönderir.
- Giriş sonrası `userprojects` claim'i alınır.
- `www.adaso.org.tr` ataması olmayan kullanıcı kartı göremez.
- Ataması olan kullanıcı kartı görür.
- Kart URL'sinde token veya kullanıcı bilgisi bulunmaz.
- Karta tıklayan kullanıcı adaso.org.tr login formunu görmeden yönetim paneline
  ulaşır.
- adaso.org.tr proje/rol policy'si başarısızsa erişim reddedilir.
