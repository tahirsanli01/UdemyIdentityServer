// Copyright (c) Brock Allen & Dominick Baier. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root for license information.

using ADASOIdentityServer.AuthServer.Models;
using ADASOIdentityServer.AuthServer.Quickstart.Account;

//using ADASOIdentityServer.AuthServer.Quickstart.Account;
using ADASOIdentityServer.AuthServer.Repository;
using ADASOIdentityServer.AuthServer.Services;
using IdentityModel;
using IdentityServer4;
using IdentityServer4.Events;

using IdentityServer4.Models;
using IdentityServer4.Services;
using IdentityServer4.Stores;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace IdentityServerHost.Quickstart.UI
{
    /// <summary>
    /// This sample controller implements a typical login/logout/provision workflow for local and external accounts.
    /// The login service encapsulates the interactions with the user data store. This data store is in-memory only and cannot be used for production!
    /// The interaction service provides a way for the UI to communicate with identityserver for validation and context retrieval
    /// </summary>
    [SecurityHeaders]
    [AllowAnonymous]
    public class AccountController : Controller
    {
        private readonly IIdentityServerInteractionService _interaction;
        private readonly IClientStore _clientStore;
        private readonly IAuthenticationSchemeProvider _schemeProvider;
        private readonly IEventService _events;
        private readonly ICustomUserRepository _customUserRepository;
        private readonly IEmailService _emailService;
        private readonly RazorViewToStringRenderer _razorViewToStringRenderer;
        public AccountController(
            ICustomUserRepository customUserRepository,
            IIdentityServerInteractionService interaction,
            IClientStore clientStore,
            IAuthenticationSchemeProvider schemeProvider,
            IEventService events,
            IEmailService emailService,
            RazorViewToStringRenderer razorViewToStringRenderer
          )
        {
            // if the TestUserStore is not in DI, then we'll just use the global users collection
            // this is where you would plug in your own custom identity management library (e.g. ASP.NET Identity)

            _interaction = interaction;
            _clientStore = clientStore;
            _schemeProvider = schemeProvider;
            _events = events;
            _customUserRepository = customUserRepository;
            _emailService = emailService;
            _razorViewToStringRenderer = razorViewToStringRenderer;
        }

        /// <summary>
        /// Entry point into the login workflow
        /// </summary>
        [HttpGet]
        public async Task<IActionResult> Login(string returnUrl)
        {

            // build a model so we know what to show on the login page
            var vm = await BuildLoginViewModelAsync(returnUrl);

            if (vm.IsExternalLoginOnly)
            {
                // we only have one option for logging in and it's an external provider
                return RedirectToAction("Challenge", "External", new { scheme = vm.ExternalLoginScheme, returnUrl });
            }

            return View(vm);
        }

        /// <summary>
        /// Handle postback from username/password login
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Login(LoginInputModel model, string button)
        {
            // check if we are in the context of an authorization request
            var context = await _interaction.GetAuthorizationContextAsync(model.ReturnUrl);

            // the user clicked the "cancel" button
            if (button != "login")
            {
                if (context != null)
                {
                    // if the user cancels, send a result back into IdentityServer as if they
                    // denied the consent (even if this client does not require consent).
                    // this will send back an access denied OIDC error response to the client.
                    await _interaction.DenyAuthorizationAsync(context, AuthorizationError.AccessDenied);

                    // we can trust model.ReturnUrl since GetAuthorizationContextAsync returned non-null
                    if (context.Client.IsImplicitOnly())
                    {
                        // The client is native, so this change in how to
                        // return the response is for better UX for the end user.
                        return this.LoadingPage("Redirect", model.ReturnUrl);
                    }

                    return Redirect(model.ReturnUrl);
                }
                else
                {
                    // since we don't have a valid context, then we just go back to the home page
                    return Redirect("~/");
                }
            }

            if (ModelState.IsValid)
            {
                if (await _customUserRepository.HasMultipleActiveMemberships(model.Email))
                {
                    ModelState.AddModelError(string.Empty,
                        "E-posta adresiniz birden fazla firmaya kayıtlı olduğu için giriş işlemi tamamlanamadı. " +
                        "Lütfen sicil birimimizle sicil@adaso.org.tr üzerinden iletişime geçiniz.");
                    ModelState.AddModelError(string.Empty,
                        "Firma unvanınızı, firma yetkili e-posta adresinizi ve oda sicil numaranızı " +
                        "yetkili beyanı olarak KEP adresinizden adanasanayiodasi@hs01.kep.tr adresine iletebilirsiniz.");
                    var conflictVm = await BuildLoginViewModelAsync(model);
                    return View(conflictVm);
                }

                // validate username/password against in-memory store
                if (await _customUserRepository.Validate(model.Email, model.Password))
                {
                    var user = await _customUserRepository.FindByEmail(model.Email);
                    await _events.RaiseAsync(new UserLoginSuccessEvent(user.UserName, user.Id.ToString(), user.UserName, clientId: context?.Client.ClientId));

                    // only set explicit expiration here if user chooses "remember me".
                    // otherwise we rely upon expiration configured in cookie middleware.
                    AuthenticationProperties props = null;
                    if (AccountOptions.AllowRememberLogin && model.RememberLogin)
                    {
                        props = new AuthenticationProperties
                        {
                            IsPersistent = true,
                            ExpiresUtc = DateTimeOffset.UtcNow.Add(AccountOptions.RememberMeLoginDuration)
                        };
                    };

                    // issue authentication cookie with subject ID and username
                    var isuser = new IdentityServerUser(user.Id.ToString())
                    {
                        DisplayName = user.UserName
                    };

                    await HttpContext.SignInAsync(isuser, props);

                    if (context != null)
                    {
                        if (context.Client.IsImplicitOnly())
                        {
                            // The client is native, so this change in how to
                            // return the response is for better UX for the end user.
                            return this.LoadingPage("Redirect", model.ReturnUrl);
                        }

                        // we can trust model.ReturnUrl since GetAuthorizationContextAsync returned non-null
                        return Redirect(model.ReturnUrl);
                    }

                    // request for a local page
                    if (Url.IsLocalUrl(model.ReturnUrl))
                    {
                        return Redirect(model.ReturnUrl);
                    }
                    else if (string.IsNullOrEmpty(model.ReturnUrl))
                    {
                        return Redirect("~/");
                    }
                    else
                    {
                        // user might have clicked on a malicious link - should be logged
                        throw new Exception("invalid return URL");
                    }
                }

                await _events.RaiseAsync(new UserLoginFailureEvent(model.Email, "invalid credentials", clientId: context?.Client.ClientId));
                ModelState.AddModelError(string.Empty, AccountOptions.InvalidCredentialsErrorMessage);
            }

            // something went wrong, show form with error
            var vm = await BuildLoginViewModelAsync(model);
            return View(vm);
        }

        //sign-up
        [HttpGet("sign-up")]
        public async Task<IActionResult> Register(string returnUrl)
        {
            var context = await _interaction.GetAuthorizationContextAsync(returnUrl);

            if (context == null && !Url.IsLocalUrl(returnUrl))
            {
                returnUrl = Url.Content("~/"); // fallback
            }

            var vm = new RegisterViewModel
            {
                ReturnUrl = returnUrl,
                EnableLocalLogin = context?.IdP == null || context.IdP == IdentityServerConstants.LocalIdentityProvider
            };


            if (context?.IdP != null && context.IdP != IdentityServerConstants.LocalIdentityProvider)
            {
                vm.ExternalProviders = new[] { new ExternalProvider { AuthenticationScheme = context.IdP, DisplayName = context.IdP } };
            }

            return View(vm);
        }

        [HttpPost("sign-up")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Register(RegisterViewModel model)
        {
            if (ModelState.IsValid)
            {
                var user = await _customUserRepository.FindByEmail(model.Email);
                var existingUsers = await _customUserRepository.ExistUser(model.Email);

                if (user == null || !existingUsers)
                {
                    var isInternalStaff = IsInternalStaffEmail(model.Email);
                    // Bu ön ek yalnız yeni dış üye doğrulamalarında kullanılır.
                    // Şifre sıfırlama kodları mevcut hesabın girişini engellemez.
                    var token = isInternalStaff ? null : "SIGNUP-" + Guid.NewGuid().ToString("N");

                    CustomUser customuser = new CustomUser
                    {
                        UserName = model.Name + " " + model.Surname,
                        Email = model.Email,
                        Password = model.Password,
                        // ADASO personel e-posta hesapları kurum tarafından yönetilir.
                        // Bu hesaplarda ikinci bir e-posta doğrulama adımı istenmez.
                        EmailConfirmed = isInternalStaff,
                        EmailConfirmationCode = token,
                        EmailConfirmationExpiry = isInternalStaff ? null : DateTime.UtcNow.AddHours(24)
                    };

                    var newUser = await _customUserRepository.AddUser(customuser);

                    if (!isInternalStaff)
                    {
                        var callbackUrl = Url.Action("ConfirmEmail", "Account",
                                          new { userId = newUser.Id, code = token, return_url = model.ReturnUrl },
                                          protocol: HttpContext.Request.Scheme);

                        var contact = new ConfirmEmailModel
                        {
                            UserName = newUser.UserName,
                            CallbackUrl = callbackUrl,
                            ReturnUrl = model.ReturnUrl
                        };

                        var emailBody = await _razorViewToStringRenderer.RenderViewToStringAsync(ControllerContext, "~/Views/Shared/EmailTemplate_ConfirmEmail.cshtml", contact);
                        var delivery = await _emailService.SendEmailAsync(new EmailDto
                        {
                            Subject = "Hesap Doğrulama",
                            Email = newUser.Email,
                            FullName = newUser.UserName,
                            Body = emailBody
                        });

                        if (!delivery.IsSuccess)
                        {
                            ModelState.AddModelError(string.Empty, "Doğrulama e-postası gönderilemedi. Lütfen daha sonra tekrar deneyiniz.");
                            return View(model);
                        }

                        ModelState.AddModelError(string.Empty, "E-posta adresinize hesap doğrulama bağlantısı gönderildi. Lütfen bağlantıyı açarak giriş işlemini tamamlayınız.");
                        model.Email = string.Empty;
                        return View(model);
                    }

                    //var code = await _userManager.GenerateEmailConfirmationTokenAsync(user);
                    //var callbackUrl = Url.Action("ConfirmEmail", "Account", new { userId = user.Id, code = code }, protocol: HttpContext.Request.Scheme);

                    //await _emailSender.SendEmailAsync(model.Email, "Confirm your account",
                    //   $"Please confirm your account by clicking this link: <a href='{callbackUrl}'>link</a>");

                    //await _signInManager.SignInAsync(newUser, isPersistent: false);

                    var isuser = new IdentityServerUser(newUser.Id.ToString())
                    {
                        DisplayName = newUser.UserName
                    };

                    await HttpContext.SignInAsync(isuser);

                    if (Url.IsLocalUrl(model.ReturnUrl))
                    {
                        return Redirect(model.ReturnUrl);
                    }
                    else if (string.IsNullOrEmpty(model.ReturnUrl))
                    {
                        return Redirect("~/");
                    }
                    else
                    {
                        // user might have clicked on a malicious link - should be logged
                        throw new Exception("Geçersiz dönüş urlsi.");
                    }
                }

                ModelState.AddModelError(string.Empty, "Bu e-postaya sahip kullanıcı zaten var.");
            }

            return View(model);
        }

        /// <summary>
        /// Show logout page
        /// </summary>
        [HttpGet]
        public async Task<IActionResult> Logout(string logoutId)
        {
            // build a model so the logout page knows what to display
            var vm = await BuildLogoutViewModelAsync(logoutId);

            if (vm.ShowLogoutPrompt == false)
            {
                // if the request for logout was properly authenticated from IdentityServer, then
                // we don't need to show the prompt and can just log the user out directly.
                return await Logout(vm);
            }

            return View(vm);
        }

        /// <summary>
        /// Handle logout page postback
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Logout(LogoutInputModel model)
        {
            // build a model so the logged out page knows what to display
            var vm = await BuildLoggedOutViewModelAsync(model.LogoutId);

            if (User?.Identity.IsAuthenticated == true)
            {
                // delete local authentication cookie
                await HttpContext.SignOutAsync();

                // raise the logout event
                var subjectId = User.FindFirst(IdentityModel.JwtClaimTypes.Subject)?.Value;
                var displayName = User.Identity?.Name ?? User.FindFirst("name")?.Value;
                await _events.RaiseAsync(new UserLogoutSuccessEvent(subjectId, displayName));
            }

            // check if we need to trigger sign-out at an upstream identity provider
            if (vm.TriggerExternalSignout)
            {
                // build a return URL so the upstream provider will redirect back
                // to us after the user has logged out. this allows us to then
                // complete our single sign-out processing.
                string url = Url.Action("Logout", new { logoutId = vm.LogoutId });

                // this triggers a redirect to the external provider for sign-out
                return SignOut(new AuthenticationProperties { RedirectUri = url }, vm.ExternalAuthenticationScheme);
            }

            return View("LoggedOut", vm);
        }

        // <ConfirmEmail>
        //Httpget ConfirmEmail
        public async Task<IActionResult> ConfirmEmail(int userId, string code,string return_url)
        {

            if (userId == 0 || string.IsNullOrEmpty(code))
                return RedirectToAction("Index", "Home");

            var user = await _customUserRepository.FindById(userId);
            if (user == null)
            {
                return NotFound($"Kullanıcı ID'si '{userId}' olan kullanıcı bulunamadı.");
            }

            // Kod geçerliliğini kontrol et
            if (user.EmailConfirmationCode == code && user.EmailConfirmationExpiry > DateTime.UtcNow)
            {
                user.EmailConfirmed = true;
                user.EmailConfirmationCode = null; // token bir kere kullanılmalı
                user.EmailConfirmationExpiry = null;
                await _customUserRepository.UpdateUser(user);

                var loginViewModel = new LoginViewModel
                {
                    ReturnUrl = return_url,
                    Email = user.Email,
                    EnableLocalLogin = true,
                    AllowRememberLogin = AccountOptions.AllowRememberLogin
                };

                return View("ConfirmEmail", loginViewModel); // Başarılı onay
            }

            return BadRequest("Geçersiz veya süresi dolmuş onay kodu.");
        }

        // <PasswordReset>
        //Httpget PasswordReset
        [HttpGet("password-reset")]
        public IActionResult PasswordReset(string returnUrl)
        {
            var model = new PasswordResetViewModel();
            model.ReturnUrl = returnUrl;
            return View(model);
        }

        [HttpPost("password-reset")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> PasswordReset(PasswordResetViewModel model)
        {
            if (ModelState.IsValid)
            {
                var user = await _customUserRepository.FindByEmail(model.Email);

                // Şifre sıfırlama bağlantısının kendisi e-posta sahipliğini doğrular.
                // Bu nedenle eski üyeler/personel için EmailConfirmed koşulu aranmaz.
                if (user != null)
                {
                    var token = Guid.NewGuid().ToString();
                    user.EmailConfirmationCode = token;
                    user.EmailConfirmationExpiry = DateTime.UtcNow.AddHours(2);
                    await _customUserRepository.UpdateUser(user);

                    var callbackUrl = Url.Action("ResetPassword", "Account",
                                      new { userId = user.Id, code = token, return_url = model.ReturnUrl },
                                      protocol: HttpContext.Request.Scheme);

                    var contact = new ResetPasswordModel
                    {
                        UserName = user.UserName,
                        Email = user.Email,
                        MembershipName = user.UserName,
                        IsInitialPasswordSetup = false,
                        CallbackUrl = callbackUrl
                    };

                    var emailBody = await _razorViewToStringRenderer.RenderViewToStringAsync(ControllerContext, "~/Views/Shared/EmailTemplate_ResetPassword.cshtml", contact);

                    var emailDto = new EmailDto
                    {
                        Subject = "Şifre Sıfırlama",
                        Email = user.Email,
                        FullName = user.UserName,
                        Body = emailBody
                    };

                    var delivery = await _emailService.SendEmailAsync(emailDto);
                    if (!delivery.IsSuccess)
                    {
                        ModelState.AddModelError(string.Empty, "Şifre sıfırlama e-postası gönderilemedi. Lütfen daha sonra tekrar deneyiniz.");
                        return View(model);
                    }

                    ModelState.AddModelError(string.Empty, "E-posta adresinize, şifre sıfırlama ile ilgili bir mesaj gönderdik. Lütfen e-postanızı kontrol ediniz.");

                    model.Email = string.Empty;

                    return View(model);
                }
            }

            return View(model);
        }

        [HttpGet("reset-password")]
        public async Task<IActionResult> ResetPassword(int userId, string code, string return_url)
        {

            var user = await _customUserRepository.FindById(userId);

            // İlk parola belirleme bağlantısı, e-posta doğrulamasını da tamamlar.
            // Bu nedenle doğrulama durumu yerine tek kullanımlık token doğrulanır.
            if (user != null)
            {
                if (userId == 0 || string.IsNullOrEmpty(code))
                    return RedirectToAction("Index", "Home");
                if (user == null)
                {
                    return NotFound($"Kullanıcı ID'si '{userId}' olan kullanıcı bulunamadı.");
                }
                // Kod geçerliliğini kontrol et
                if (user.EmailConfirmationCode == code && user.EmailConfirmationExpiry > DateTime.UtcNow)
                {
                    var model = new ResetPasswordViewModel
                    {
                        Code = code,
                        UserId = userId,
                        ReturnUrl = return_url
                    };

                    return View(model); // Başarılı onay
                }

            }
            return BadRequest("Geçersiz veya süresi dolmuş şifre sıfırlama kodu.");
        }

        [HttpPost("reset-password")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ResetPassword(ResetPasswordViewModel model)
        {
            if (ModelState.IsValid)
            {
                var user = await _customUserRepository.FindById(model.UserId);
                if (user != null)
                {
                    // Kod geçerliliğini kontrol et
                    if (user.EmailConfirmationCode == model.Code && user.EmailConfirmationExpiry > DateTime.UtcNow)
                    {
                        user.Password = model.Password;
                        user.EmailConfirmed = true;
                        user.EmailConfirmationCode = null; // token bir kere kullanılmalı
                        user.EmailConfirmationExpiry = null;
                        await _customUserRepository.UpdateUser(user);
                        var loginViewModel = new LoginViewModel
                        {
                            ReturnUrl = model.ReturnUrl,
                            Email = user.Email,
                            EnableLocalLogin = true,
                            AllowRememberLogin = AccountOptions.AllowRememberLogin
                        };
                        
                        return View("ResetPasswordConfirm", loginViewModel); // Başarılı onay
                    }
                    ModelState.AddModelError(string.Empty, "Geçersiz veya süresi dolmuş şifre sıfırlama kodu.");
                    return View(model);
                }
                ModelState.AddModelError(string.Empty, "Kullanıcı bulunamadı veya e-posta doğrulanmamış.");

                return View(model);
            }
            return View(model);
        }

        //ResetPasswordConfirm
        [HttpGet("reset-password-confirm")]        
        public IActionResult ResetPasswordConfirm()
        {
            return View();
        }

        [HttpGet]
        public IActionResult AccessDenied()
        {
            return View();
        }

        private static bool IsInternalStaffEmail(string? email) =>
            !string.IsNullOrWhiteSpace(email) &&
            email.Trim().EndsWith("@adaso.org.tr", StringComparison.OrdinalIgnoreCase);

        private async Task<LoginViewModel> BuildLoginViewModelAsync(string returnUrl)
        {
            var context = await _interaction.GetAuthorizationContextAsync(returnUrl);
            if (context?.IdP != null && await _schemeProvider.GetSchemeAsync(context.IdP) != null)
            {
                var local = context.IdP == IdentityServerConstants.LocalIdentityProvider;

                // this is meant to short circuit the UI and only trigger the one external IdP
                var vm = new LoginViewModel
                {
                    EnableLocalLogin = local,
                    ReturnUrl = returnUrl,
                    Password = context?.LoginHint,
                };

                if (!local)
                {
                    vm.ExternalProviders = new[] { new ExternalProvider { AuthenticationScheme = context.IdP } };
                }

                return vm;
            }

            var schemes = await _schemeProvider.GetAllSchemesAsync();

            var providers = schemes
                .Where(x => x.DisplayName != null)
                .Select(x => new ExternalProvider
                {
                    DisplayName = x.DisplayName ?? x.Name,
                    AuthenticationScheme = x.Name
                }).ToList();

            var allowLocal = true;
            if (context?.Client.ClientId != null)
            {
                var client = await _clientStore.FindEnabledClientByIdAsync(context.Client.ClientId);
                if (client != null)
                {
                    allowLocal = client.EnableLocalLogin;

                    if (client.IdentityProviderRestrictions != null && client.IdentityProviderRestrictions.Any())
                    {
                        providers = providers.Where(provider => client.IdentityProviderRestrictions.Contains(provider.AuthenticationScheme)).ToList();
                    }
                }
            }

            return new LoginViewModel
            {
                AllowRememberLogin = AccountOptions.AllowRememberLogin,
                EnableLocalLogin = allowLocal && AccountOptions.AllowLocalLogin,
                ReturnUrl = returnUrl,
                Email = context?.LoginHint,
                ExternalProviders = providers.ToArray()
            };
        }

        private async Task<LoginViewModel> BuildLoginViewModelAsync(LoginInputModel model)
        {
            var vm = await BuildLoginViewModelAsync(model.ReturnUrl);
            vm.Email = model.Email;
            vm.Password = model.Password;
            vm.RememberLogin = model.RememberLogin;
            return vm;
        }

        private async Task<LogoutViewModel> BuildLogoutViewModelAsync(string logoutId)
        {
            var vm = new LogoutViewModel { LogoutId = logoutId, ShowLogoutPrompt = AccountOptions.ShowLogoutPrompt };

            if (User?.Identity.IsAuthenticated != true)
            {
                // if the user is not authenticated, then just show logged out page
                vm.ShowLogoutPrompt = false;
                return vm;
            }

            var context = await _interaction.GetLogoutContextAsync(logoutId);
            if (context?.ShowSignoutPrompt == false)
            {
                // it's safe to automatically sign-out
                vm.ShowLogoutPrompt = false;
                return vm;
            }

            // show the logout prompt. this prevents attacks where the user
            // is automatically signed out by another malicious web page.
            return vm;
        }

        private async Task<LoggedOutViewModel> BuildLoggedOutViewModelAsync(string logoutId)
        {
            // get context information (client name, post logout redirect URI and iframe for federated signout)
            var logout = await _interaction.GetLogoutContextAsync(logoutId);

            var vm = new LoggedOutViewModel
            {
                AutomaticRedirectAfterSignOut = AccountOptions.AutomaticRedirectAfterSignOut,
                PostLogoutRedirectUri = logout?.PostLogoutRedirectUri,
                ClientName = string.IsNullOrEmpty(logout?.ClientName) ? logout?.ClientId : logout?.ClientName,
                SignOutIframeUrl = logout?.SignOutIFrameUrl,
                LogoutId = logoutId
            };

            if (User?.Identity.IsAuthenticated == true)
            {
                var idp = User.FindFirst(JwtClaimTypes.IdentityProvider)?.Value;
                if (idp != null && idp != IdentityServer4.IdentityServerConstants.LocalIdentityProvider)
                {
                    var providerSupportsSignout = await HttpContext.GetSchemeSupportsSignOutAsync(idp);
                    if (providerSupportsSignout)
                    {
                        if (vm.LogoutId == null)
                        {
                            // if there's no current logout context, we need to create one
                            // this captures necessary info from the current logged in user
                            // before we signout and redirect away to the external IdP for signout
                            vm.LogoutId = await _interaction.CreateLogoutContextAsync();
                        }

                        vm.ExternalAuthenticationScheme = idp;
                    }
                }
            }

            return vm;
        }

    }
}
