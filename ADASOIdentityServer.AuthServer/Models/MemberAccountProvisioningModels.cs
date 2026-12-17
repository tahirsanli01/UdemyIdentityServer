using System.ComponentModel.DataAnnotations;

namespace ADASOIdentityServer.AuthServer.Models;

public sealed class MemberAccountProvisioningRequest
{
    [Required, EmailAddress]
    public string Email { get; set; } = string.Empty;

    [Required, MaxLength(50)]
    public string MembershipOid { get; set; } = string.Empty;

    [Required, MaxLength(250)]
    public string MemberName { get; set; } = string.Empty;
}

public sealed class MemberAccountProvisioningResponse
{
    public int UserId { get; set; }
    public bool ExistingAccount { get; set; }
    public string Message { get; set; } = string.Empty;
}
