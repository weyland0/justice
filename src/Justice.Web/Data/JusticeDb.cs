using Microsoft.EntityFrameworkCore;

namespace Justice.Web.Data;

public sealed class JusticeDb(DbContextOptions<JusticeDb> options) : DbContext(options)
{
    public DbSet<Account> Accounts => Set<Account>();
    public DbSet<Department> Departments => Set<Department>();
    public DbSet<DepartmentAccess> DepartmentAccess => Set<DepartmentAccess>();
    public DbSet<AuditEntry> Audit => Set<AuditEntry>();
    public DbSet<RequestReceipt> RequestReceipts => Set<RequestReceipt>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        builder.ApplyConfigurationsFromAssembly(typeof(JusticeDb).Assembly);
    }
}
