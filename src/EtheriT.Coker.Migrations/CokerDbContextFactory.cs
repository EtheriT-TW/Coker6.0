using EtheriT.Coker.EntityFrameworkCore.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace EtheriT.Coker.Migrations;

/// <summary>Creates the context for EF Core tools only; the websites never use it.</summary>
public sealed class CokerDbContextFactory : IDesignTimeDbContextFactory<CokerDbContext>
{
    private const string ConnectionVariable = "COKER_MIGRATIONS_CONNECTION";

    // Local developer database only, matching Web.MVC appsettings.json. Servers are updated with Script-Migration.
    private const string LocalConnection =
        "Server=localhost; Database=Coker6; Trusted_Connection=True; MultipleActiveResultSets=True; TrustServerCertificate=True;";

    public CokerDbContext CreateDbContext(string[] args)
    {
        var connection = Environment.GetEnvironmentVariable(ConnectionVariable);
        var options = new DbContextOptionsBuilder<CokerDbContext>()
            .UseSqlServer(
                string.IsNullOrWhiteSpace(connection) ? LocalConnection : connection,
                sql => sql
                    .MigrationsAssembly(typeof(CokerDbContextFactory).Assembly.GetName().Name)
                    .CommandTimeout(600))
            .Options;
        return new CokerDbContext(options);
    }
}
