namespace ADASOIdentityServer.AuthServer.Quickstart.Account
{
    public class ResetPasswordModel
    {
        public string UserName { get; set; }
        public string Email { get; set; }
        public string MembershipName { get; set; }
        public bool IsInitialPasswordSetup { get; set; }
        public string CallbackUrl { get; set; }

    }
}
