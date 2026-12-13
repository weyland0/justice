using Justice.Web.Data;
using Justice.Web.Workflow;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Npgsql;

namespace Justice.Tests;

[TestClass]
public sealed class MigrationIntegrationTests
{
    [TestMethod]
    public async Task ExistingUsersTasksReportsAndAmountsSurviveUpgrade()
    {
        var connection = Environment.GetEnvironmentVariable("JUSTICE_TEST_CONNECTION");
        if (string.IsNullOrEmpty(connection))
            Assert.Inconclusive("Dedicated PostgreSQL required");
        var schema = "upgrade_" + Guid.NewGuid().ToString("N");
        var builder = new NpgsqlConnectionStringBuilder(connection) { SearchPath = schema, Pooling = false };
        await using var admin = new NpgsqlConnection(connection);
        await admin.OpenAsync();
        await new NpgsqlCommand($"CREATE SCHEMA \"{schema}\"", admin).ExecuteNonQueryAsync();
        try
        {
            await using var db = new JusticeDb(new DbContextOptionsBuilder<JusticeDb>().UseNpgsql(builder.ConnectionString).Options);
            var migrator = db.GetService<IMigrator>();
            await migrator.MigrateAsync("20261207213809_InitialJustice");
            var department = Guid.NewGuid();
            var user = Guid.NewGuid();
            var task = Guid.NewGuid();
            var interval = Guid.NewGuid();
            var report = Guid.NewGuid();
            await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO \"Departments\"(\"Id\",\"Name\") VALUES({department},'Old department')");
            await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO \"Accounts\"(\"Id\",\"Login\",\"DisplayName\",\"PasswordHash\",\"Role\",\"Status\",\"DepartmentId\",\"SessionVersion\") VALUES({user},'legacy','Legacy user','preserved-hash',3,1,{department},0)");
            await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO \"WorkTasks\"(\"Id\",\"EmployeeId\",\"ManagerId\",\"Title\",\"Description\",\"ExpectedResult\",\"ScaleVersionId\",\"ScaleOptionId\",\"Coefficient\",\"Status\",\"TimerState\",\"Version\",\"CreatedAt\",\"AcceptedAt\",\"ActualHours\",\"WeightedHours\") VALUES({task},{user},{user},'Preserved task','d','r',{Guid.NewGuid()},{Guid.NewGuid()},1.5,4,3,5,'2026-11-01T00:00:00Z','2026-11-05T12:00:00Z',2,3)");
            await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO \"WorkIntervals\"(\"Id\",\"TaskId\",\"EmployeeId\",\"Start\",\"End\",\"Version\") VALUES({interval},{task},{user},'2026-11-05T09:00:00Z','2026-11-05T11:00:00Z',2)");
            await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO \"WorkReports\"(\"Id\",\"TaskId\",\"Revision\",\"SubmittedBy\",\"Text\",\"SubmittedAt\",\"Decision\",\"ReviewedAt\") VALUES({report},{task},1,{user},'Original report','2026-11-05T11:30:00Z',1,'2026-11-05T12:00:00Z')");
            await migrator.MigrateAsync();
            var old = await db.Accounts.AsNoTracking().SingleAsync(x => x.Id == user);
            Assert.AreEqual("preserved-hash", old.PasswordHash);
            Assert.IsTrue(old.HasRole(Justice.Contracts.UserRole.Director));
            Assert.AreEqual(1L, old.Version);
            Assert.IsTrue(await db.DepartmentAccess.AnyAsync(x => x.DirectorId == user && x.DepartmentId == department));
            var saved = await db.Set<WorkTask>().SingleAsync(x => x.Id == task);
            Assert.AreEqual(7200000L, saved.ActualMilliseconds);
            Assert.AreEqual(10800000m, saved.WeightedMilliseconds);
            Assert.AreEqual(1.5m, saved.Coefficient);
            var snapshot = await db.Set<WorkReport>().SingleAsync(x => x.Id == report);
            Assert.AreEqual("Original report", snapshot.Text);
            Assert.IsTrue(snapshot.IntervalsSnapshotJson.Contains(interval.ToString()));
        }
        finally { await new NpgsqlCommand($"DROP SCHEMA \"{schema}\" CASCADE", admin).ExecuteNonQueryAsync(); }
    }
}
