using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace MojeKpir.Infrastructure.Persistence;

/// <summary>Dla <c>dotnet ef</c> i bundle migracji; connection string z <c>MOJEKPIR_MIGRATIONS_CONNECTION</c> (rola owner).</summary>
internal sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext(string[] args)
    {
        var connection = Environment.GetEnvironmentVariable("MOJEKPIR_MIGRATIONS_CONNECTION")
            ?? "Host=localhost;Database=mojekpir;Username=mojekpir_owner";

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(connection)
            .UseSnakeCaseNamingConvention()
            .Options;

        return new AppDbContext(options, new ModelAssemblies([typeof(AppDbContext).Assembly]));
    }
}
