using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Justice.Web.Data;

public sealed class JusticeDbFactory : IDesignTimeDbContextFactory<JusticeDb>
{
    public JusticeDb CreateDbContext(string[] args)
    {
        var connection = Environment.GetEnvironmentVariable("ConnectionStrings__Justice") ??
            "Host=localhost;Database=justice;Username=justice";
        return new JusticeDb(new DbContextOptionsBuilder<JusticeDb>().UseNpgsql(connection).Options);
    }
}
