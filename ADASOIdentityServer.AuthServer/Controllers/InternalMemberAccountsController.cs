using ADASOIdentityServer.AuthServer.Models;
using ADASOIdentityServer.AuthServer.Quickstart.Account;
using ADASOIdentityServer.AuthServer.Services;
using ADASOIdentityServer.Database.Contexts;
using ADASOIdentityServer.Database.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using System;
using System.Linq;
using System.Security.Cryptography;
using System.Threading.Tasks;

namespace ADASOIdentityServer.AuthServer.Controllers;

/// <summary>Only for the controlled membership sync desktop application; protected by a deployment-only key.</summary>
[ApiController]
[Route("internal/member-accounts")]
public sealed class InternalMemberAccountsController : Controller
{
    private const string ApiKeyHeader = "X-Internal-Api-Key";
    private readonly AuthDbContext _db;
    private readonly IEmailService _emailService;
    private readonly RazorViewToStringRenderer _viewRenderer;
    private readonly IConfiguration _configuration;

    public InternalMemberAccountsController(AuthDbContext db, IEmailService emailService,
        RazorViewToStringRenderer viewRenderer, IConfiguration configuration)
    {
        _db = db;
        _emailService = emailService;
        _viewRenderer = viewRenderer;
        _configuration = configuration;
    }

    [HttpPost("provision-password-setup")]
    public async Task<ActionResult<MemberAccountProvisioningResponse>> ProvisionPasswordSetup(MemberAccountProvisioningRequest request)
    {
        if (!IsAuthorized()) return Unauthorized();

        var email = (request.Email ?? string.Empty).Trim();
        var oid = (request.MembershipOid ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(oid)) return ValidationProblem();

        var sameEmailMembers = await _db.Users
            .Where(x => x.UserTypeId == 2 && x.Email == email && x.IsActive != false)
            .OrderBy(x => x.Id)
            .ToListAsync();
        if (sameEmailMembers.Any(x => !string.Equals(x.TobbUyelikOid, oid, StringComparison.OrdinalIgnoreCase)))
            return Conflict("Bu e-posta başka etkin bir üyeliğe bağlıdır; otomatik hesap oluşturulamaz.");

        var inactiveSameEmail = await _db.Users.AnyAsync(x => x.UserTypeId == 2 && x.Email == email && x.IsActive == false);
        if (inactiveSameEmail)
            return Conflict("Bu e-posta için pasif üye hesabı var; yeniden etkinleştirme manuel incelenmelidir.");

        var user = sameEmailMembers.SingleOrDefault();
        var existing = user != null;
        if (user == null)
        {
            var memberRole = await _db.Roles.SingleOrDefaultAsync(x => x.Name == "Member");
            var crmProject = await _db.Projects.SingleOrDefaultAsync(x => x.ShortName == "Crm");
            var readerRole = await _db.ProjectRole.SingleOrDefaultAsync(x => x.Name == "Reader");
            if (memberRole == null || crmProject == null || readerRole == null)
                return Problem("Üye CRM rol tanımları eksik olduğu için hesap oluşturulamadı.", statusCode: StatusCodes.Status500InternalServerError);

            user = new Users
            {
                RoleId = memberRole.Id,
                UserTypeId = 2,
                IsActive = true,
                PersonelTitleId = 1,
                DepartmentId = 1,
                ConsultantId = 1,
                Name = request.MemberName.Trim(),
                Surname = string.Empty,
                Email = email,
                // Parola e-postaya gönderilmez; bu rastgele değer yalnız tokenla belirleme tamamlanana kadar kullanılmaz.
                Password = Guid.NewGuid().ToString("N"),
                EmailConfirmed = false,
                Country = "Türkiye",
                City = "Adana",
                Avatar = "default.png",
                TobbUyelikOid = oid
            };
            _db.Users.Add(user);
            await _db.SaveChangesAsync();
            _db.UserProjects.Add(new UserProjects { UserId = user.Id, ProjectId = crmProject.Id });
            await _db.SaveChangesAsync();
            var userProject = await _db.UserProjects.SingleAsync(x => x.UserId == user.Id && x.ProjectId == crmProject.Id);
            _db.UserProjectRole.Add(new UserProjectRole { UserProjectsId = userProject.Id, ProjectRoleId = readerRole.Id });
        }

        var token = Guid.NewGuid().ToString("N");
        user.EmailConfirmationCode = token;
        user.EmailConfirmationExpiry = DateTime.UtcNow.AddHours(2);
        await _db.SaveChangesAsync();

        var callbackUrl = Url.Action("ResetPassword", "Account", new { userId = user.Id, code = token }, protocol: Request.Scheme);
        var body = await _viewRenderer.RenderViewToStringAsync(ControllerContext,
            "~/Views/Shared/EmailTemplate_ResetPassword.cshtml",
            new ResetPasswordModel
            {
                UserName = user.Name,
                Email = user.Email,
                MembershipName = user.Name,
                IsInitialPasswordSetup = true,
                CallbackUrl = callbackUrl!
            });
        var delivery = await _emailService.SendEmailAsync(new EmailDto
        {
            Subject = "Şifre Belirleme",
            Email = user.Email,
            FullName = user.Name,
            Body = body
        });
        if (!delivery.IsSuccess) return Problem("Hesap oluşturuldu ancak e-posta gönderilemedi: " + string.Join(" ", delivery.ErrorMessage ?? []), statusCode: StatusCodes.Status502BadGateway);

        return Ok(new MemberAccountProvisioningResponse
        {
            UserId = user.Id,
            ExistingAccount = existing,
            Message = existing ? "Mevcut hesap için şifre belirleme bağlantısı gönderildi." : "Üye hesabı oluşturuldu ve şifre belirleme bağlantısı gönderildi."
        });
    }

    private bool IsAuthorized()
    {
        var expected = _configuration["InternalMemberProvisioning:ApiKey"];
        if (string.IsNullOrWhiteSpace(expected) || !Request.Headers.TryGetValue(ApiKeyHeader, out var supplied)) return false;
        var left = System.Text.Encoding.UTF8.GetBytes(expected);
        var right = System.Text.Encoding.UTF8.GetBytes(supplied.ToString());
        return left.Length == right.Length && CryptographicOperations.FixedTimeEquals(left, right);
    }
}
