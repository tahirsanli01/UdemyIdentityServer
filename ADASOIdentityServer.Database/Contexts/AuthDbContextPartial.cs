using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace ADASOIdentityServer.Database.Contexts
{
    public partial class AuthDbContext : DbContext
    {
        protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
        {
            const string productionConnectionString = "Server=172.20.1.51,1433;Database=AuthDb;User Id=sa;Password=AdasoD@tA1966##!!;Encrypt=True;TrustServerCertificate=True";
            var environment = Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT")
                ?? Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT");

            if (string.Equals(environment, "Development", StringComparison.OrdinalIgnoreCase))
            {
                var developmentConnectionString = new SqlConnectionStringBuilder(productionConnectionString)
                {
                    DataSource = "176.235.236.6"
                };
                optionsBuilder.UseSqlServer(developmentConnectionString.ConnectionString);
            }
            else
            {
                optionsBuilder.UseSqlServer(productionConnectionString);
            }
            base.OnConfiguring(optionsBuilder);
        }
    }
}
