using System.Data;
using Justice.Contracts;
using Justice.Web.Api;
using Justice.Web.Application.Accounts;
using Justice.Web.Application.Common;
using Justice.Web.Application.Scales;
using Justice.Web.Data;
using Justice.Web.Infrastructure.Authentication;
using Justice.Web.Infrastructure.Time;
using Justice.Web.Workflow;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Npgsql;

namespace Justice.Tests;

[TestClass]
public sealed class SpecificationIntegrationTests
{
    private readonly string schema = $"spec_{Guid.NewGuid():N}";
    private string connection = ""; private DbContextOptions<JusticeDb> options = null!;
    private readonly Guid admin = Guid.NewGuid(), manager = Guid.NewGuid(), otherManager = Guid.NewGuid(), employee = Guid.NewGuid(), head = Guid.NewGuid(), department = Guid.NewGuid(), otherDepartment = Guid.NewGuid();
    private readonly Clock clock = new(new(2026, 11, 15, 12, 0, 0, TimeSpan.Zero));
    private readonly CompanyTime company = new(new ConfigurationBuilder().Build());
    private const string Password = "JusticeTest2026!";
    [TestInitialize]
    public async Task Setup()
    {
        connection = Environment.GetEnvironmentVariable("JUSTICE_TEST_CONNECTION") ?? "";
        if (connection.Length == 0)
            Assert.Inconclusive("Dedicated PostgreSQL required");
        await using var c = new NpgsqlConnection(connection);
        await c.OpenAsync();
        await new NpgsqlCommand($"CREATE SCHEMA \"{schema}\"", c).ExecuteNonQueryAsync();
        var builder = new NpgsqlConnectionStringBuilder(connection) { SearchPath = schema, Pooling = false };
        options = new DbContextOptionsBuilder<JusticeDb>().UseNpgsql(builder.ConnectionString).Options;
        await using var db = Db();
        await db.GetService<IRelationalDatabaseCreator>().CreateTablesAsync();
        db.Departments.AddRange(new Department { Id = department, Name = "D1" }, new Department { Id = otherDepartment, Name = "D2" });
        foreach (var (id, role, dep, mgr) in new[] { (admin, UserRole.Administrator, (Guid?)null, (Guid?)null), (manager, UserRole.Manager, (Guid?)department, (Guid?)null), (otherManager, UserRole.Manager, (Guid?)otherDepartment, (Guid?)null), (employee, UserRole.Employee, (Guid?)department, (Guid?)manager), (head, UserRole.Director, (Guid?)department, (Guid?)null) })
        {
            var u = new Account { Id = id, Role = role, Status = AccountStatus.Active, DepartmentId = dep, ManagerId = mgr, Login = id.ToString("N"), DisplayName = role.ToString() };
            u.PasswordHash = new PasswordHasher<Account>().HashPassword(u, Password);
            db.Add(u);
        }
        db.DepartmentAccess.Add(new()
        {
            DirectorId = head,
            DepartmentId = department
        });
        await db.SaveChangesAsync();
        var service = Management(db);
        var scale = await service.Scales.SaveDefinitionAsync(head, null, new("Demo", DemoScaleDefinition.Attributes, DemoScaleDefinition.Rules));
        await service.Scales.PublishScaleAsync(head, scale.Id, new(default)
        {
            Version = scale.Version
        });
    }
    [TestCleanup]
    public async Task Cleanup()
    {
        if (connection.Length == 0)
            return;
        await using var c = new NpgsqlConnection(connection);
        await c.OpenAsync();
        await new NpgsqlCommand($"DROP SCHEMA \"{schema}\" CASCADE", c).ExecuteNonQueryAsync();
    }
    private JusticeDb Db() => new(options);
    private AccountsService Accounts(JusticeDb db) => new(db, new PasswordHasher<Account>(), clock);
    private TestServices Management(JusticeDb db) => new(db, Accounts(db), clock, company);
    private IWorkflow Workflow(JusticeDb db) => TestServices.Workflow(db, Accounts(db), Management(db), clock);
    private async Task<WorkTaskDto> Assign()
    {
        await using var db = Db();
        var m = Management(db);
        var scale = await m.Scales.ActiveScaleAsync(manager);
        return await Workflow(db).AssignAsync(manager, new(employee, "Task", "Description", "Result", scale.Options.Single(x => x.Coefficient == 1.5m).Id));
    }
    private async Task<WorkTaskDto> Timer(Guid task, TimerAction action)
    {
        await using var db = Db();
        var w = Workflow(db);
        var t = await w.GetAsync(employee, task);
        return await w.TimerAsync(employee, task, new(action, Guid.NewGuid())
        {
            Version = t.Version,
            IntervalId = t.Intervals.SingleOrDefault(x => x.End == null)?.Id
        });
    }
    private async Task<WorkTaskDto> ReviewReady()
    {
        var t = await Assign();
        await Timer(t.Id, TimerAction.Start);
        clock.Advance(TimeSpan.FromHours(2));
        var stop = await Timer(t.Id, TimerAction.Finish);
        await using var db = Db();
        return await Workflow(db).SubmitAsync(employee, t.Id, new("Done", null, stop.Version, Guid.NewGuid()));
    }
    private static async Task<JusticeException> Error(int status, Func<Task> action)
    {
        var e = await Assert.ThrowsExceptionAsync<JusticeException>(action);
        Assert.AreEqual(status, e.StatusCode, e.Message);
        return e;
    }
    [TestMethod]
    public async Task FutureCorrectionIsRejectedAndSnapshotsKeepOriginalIntervals()
    {
        var t = await ReviewReady();
        var i = t.Intervals.Single();
        await using var db = Db();
        var w = Workflow(db);
        await Error(400, () => w.CorrectAsync(manager, t.Id, new(i.Id, i.Start, clock.GetUtcNow().AddSeconds(1), "Future", i.Version) { RequestId = Guid.NewGuid() }));
        db.ChangeTracker.Clear();
        var corrected = await w.CorrectAsync(manager, t.Id, new(i.Id, i.Start, i.Start.AddHours(1), "Verified", i.Version)
        {
            RequestId = Guid.NewGuid()
        });
        var accepted = await w.ReviewAsync(manager, t.Id, new(t.Reports[0].Id, ReviewDecision.Accept, null, corrected.Version, Guid.NewGuid()));
        Assert.AreEqual(TimeSpan.FromHours(2), accepted.Reports[0].IntervalsSnapshot.Single().End - i.Start);
        Assert.AreEqual(TimeSpan.FromHours(1), accepted.Reports[0].ReviewedIntervals.Single().End - i.Start);
        Assert.AreEqual(3600000L, accepted.ActualMilliseconds);
        Assert.AreEqual(5400000m, accepted.WeightedMilliseconds);
    }
    [TestMethod]
    public async Task FinishedTimerCanRestartButStaleCommandCannotCloseNewInterval()
    {
        var task = await Assign();
        var started = await Timer(task.Id, TimerAction.Start);
        clock.Advance(TimeSpan.FromMinutes(10));
        await Timer(task.Id, TimerAction.Finish);
        var restarted = await Timer(task.Id, TimerAction.Start);
        clock.Advance(TimeSpan.FromMinutes(5));
        await using var db = Db();
        var wf = Workflow(db);
        var e = await Error(409, () => wf.TimerAsync(employee, task.Id, new(TimerAction.Finish, Guid.NewGuid()) { Version = started.Version, IntervalId = started.Intervals[0].Id }));
        Assert.AreEqual("VERSION_CONFLICT", e.Error.Code);
        var after = await wf.GetAsync(employee, task.Id);
        Assert.AreEqual(restarted.Timer.ActiveSince, after.Timer.ActiveSince);
        Assert.AreEqual(2, after.Intervals.Count);
    }
    [TestMethod]
    public async Task PaymentRejectsStaleStatisticsAndOverlappingPeriods()
    {
        var t = await ReviewReady();
        await using (var db = Db())
        {
            await Workflow(db).ReviewAsync(manager, t.Id, new(t.Reports[0].Id, ReviewDecision.Accept, null, t.Version, Guid.NewGuid()));
        }
        var period = new PeriodQuery(new(2026, 11, 1), new(2026, 12, 1), employee);
        StatisticsDto viewed;
        await using (var db = Db())
            viewed = await Management(db).Statistics.StatisticsAsync(manager, period);
        var second = await ReviewReady();
        await using (var db = Db())
        {
            await Workflow(db).ReviewAsync(manager, second.Id, new(second.Reports[0].Id, ReviewDecision.Accept, null, second.Version, Guid.NewGuid()));
        }
        var request = new SavePaymentRequest(employee, period.From, period.To, 30000, 3000, "Accepted", null, Guid.NewGuid()) { StatisticsRevision = viewed.Revision };
        await using (var db = Db())
        {
            var e = await Error(409, () => Management(db).Payments.SavePaymentAsync(manager, request));
            Assert.AreEqual("STATS_CHANGED", e.Error.Code);
            Assert.AreEqual(0, await db.Set<Payment>().CountAsync());
        }
        await using (var db = Db())
        {
            var current = await Management(db).Statistics.StatisticsAsync(manager, period);
            await Management(db).Payments.SavePaymentAsync(manager, request with
            {
                RequestId = Guid.NewGuid(),
                StatisticsRevision = current.Revision
            });
        }
        await using (var db = Db())
        {
            var overlap = period with
            {
                From = new(2026, 11, 15),
                To = new(2026, 12, 15)
            };
            var stats = await Management(db).Statistics.StatisticsAsync(manager, overlap);
            var e = await Error(409, () => Management(db).Payments.SavePaymentAsync(manager, request with { From = overlap.From, To = overlap.To, RequestId = Guid.NewGuid(), StatisticsRevision = stats.Revision }));
            Assert.AreEqual("PERIOD_OVERLAP", e.Error.Code);
        }
    }
    [TestMethod]
    public async Task LastAdminIsProtectedAndVersionsRejectLostAccessUpdates()
    {
        await using var db = Db();
        var a = Accounts(db);
        await Error(409, () => a.UpdateAsync(admin, admin, new(AccountStatus.Blocked, UserRole.Administrator, null, null)));
        db.ChangeTracker.Clear();
        await a.UpdateAsync(admin, employee, new(AccountStatus.Active, UserRole.Employee, department, manager));
        await Error(409, () => a.UpdateAsync(admin, employee, new(AccountStatus.Active, UserRole.Employee, department, otherManager)));
        Assert.AreEqual(manager, (await db.Accounts.AsNoTracking().SingleAsync(x => x.Id == employee)).ManagerId);
    }
    [TestMethod]
    public async Task TransferRevokesEmployeeAndBothManagerSessions()
    {
        await using var db = Db();
        var sessions = new ApiSessions(db, clock, company);
        var accounts = Accounts(db);
        var e = await sessions.StartAsync(await accounts.SignInAsync(new(employee.ToString("N"), Password)), "DESKTOP", default);
        var old = await sessions.StartAsync(await accounts.SignInAsync(new(manager.ToString("N"), Password)), "WEB", default);
        var next = await sessions.StartAsync(await accounts.SignInAsync(new(otherManager.ToString("N"), Password)), "WEB", default);
        await accounts.UpdateAsync(admin, employee, new(AccountStatus.Active, UserRole.Employee, department, otherManager));
        Assert.IsNull(await sessions.FindAsync(e.AccessToken, default));
        Assert.IsNull(await sessions.FindAsync(old.AccessToken, default));
        Assert.IsNull(await sessions.FindAsync(next.AccessToken, default));
    }
    [TestMethod]
    public async Task CreatedCombinedRoleAccountMustChangeTemporaryPassword()
    {
        await using var db = Db();
        var a = Accounts(db);
        var created = await a.CreateAsync(admin, new("Combined", "combined.test", Password, [UserRole.Manager, UserRole.Administrator], department, null, []));
        Assert.IsTrue(created.RequirePasswordChange);
        var sessions = new ApiSessions(db, clock, company);
        var s = await sessions.StartAsync(created, "WEB", default);
        await Error(403, () => a.RequireAsync(created.Id, default, UserRole.Manager));
        await a.ChangePasswordAsync(created.Id, new(Password, "ChangedJustice2026!", "ChangedJustice2026!"));
        Assert.IsNull(await sessions.FindAsync(s.AccessToken, default));
        var active = await a.SignInAsync(new("combined.test", "ChangedJustice2026!"));
        Assert.AreEqual(2, active.Roles.Length);
        Assert.IsFalse(active.RequirePasswordChange);
    }
    [TestMethod]
    public async Task IncompleteScaleAndPastApprovalAreRejected()
    {
        await using var db = Db();
        var m = Management(db);
        await Error(400, () => m.Scales.SaveDefinitionAsync(head, null, new("Incomplete", DemoScaleDefinition.Attributes, DemoScaleDefinition.Rules.Take(3).ToArray())));
        var s = await m.Scales.SaveDefinitionAsync(head, null, new("Future", DemoScaleDefinition.Attributes, DemoScaleDefinition.Rules));
        await Error(400, () => m.Scales.PublishScaleAsync(head, s.Id, new(clock.GetUtcNow().AddSeconds(-1)) { Version = s.Version }));
    }
    [TestMethod]
    public async Task IdempotentAssignmentReplaysAndRejectsChangedBody()
    {
        var key = Guid.NewGuid();
        Guid id;
        async Task<MutationOutcome> Send(string title)
        {
            await using var db = Db();
            var m = Management(db);
            var scale = await m.Scales.ActiveScaleAsync(manager);
            var input = new AssignTaskRequest(employee, title, "Description", "Expected", scale.Options[0].Id);
            var opts = new Microsoft.AspNetCore.Http.Json.JsonOptions();
            opts.SerializerOptions.Converters.Add(new DecimalStringConverter());
            return await new MutationExecutor(db, Accounts(db), Options.Create(opts)).RunAsync(manager, key, "v1.test.assign", input, UserRole.Manager, "employee", employee, () => Workflow(db).AssignAsync(manager, input), 201);
        }
        var first = await Send("Original");
        id = first.Body.GetProperty("id").GetGuid();
        var replay = await Send("Original");
        Assert.AreEqual(id, replay.Body.GetProperty("id").GetGuid());
        var e = await Error(409, () => Send("Changed"));
        Assert.AreEqual("IDEMPOTENCY_CONFLICT", e.Error.Code);
        await using var db = Db();
        Assert.AreEqual(1, await db.Set<WorkTask>().CountAsync());
    }
    [TestMethod]
    public async Task ExactRoundingSumsMillisecondsBeforeDisplay()
    {
        var from = new DateOnly(2026, 11, 1);
        var to = from.AddMonths(1);
        await using var db = Db();
        foreach (var n in new[] { 1, 2 })
            db.Add(new WorkTask { Id = Guid.NewGuid(), EmployeeId = employee, ManagerId = manager, Title = "18s", Description = "d", ExpectedResult = "r", Coefficient = 1, Status = WorkStatus.Accepted, TimerState = TimerState.Finished, CreatedAt = clock.GetUtcNow(), AcceptedAt = clock.GetUtcNow(), ActualMilliseconds = 18000, WeightedMilliseconds = 18000, ActualHours = .005m, WeightedHours = .005m });
        await db.SaveChangesAsync();
        var s = await Management(db).Statistics.StatisticsAsync(manager, new(from, to, employee));
        Assert.AreEqual(36000L, s.ActualMilliseconds);
        Assert.AreEqual(.01m, s.ActualHours);
        Assert.AreEqual(.01m, s.WeightedHours);
    }

    [TestMethod]
    public async Task AThirdAttributeIsStoredWithoutCollidingWithDemoPairs()
    {
        await using var db = Db();
        var m = Management(db);
        var definitions = DemoScaleDefinition.Attributes.Append(new AttributeDefinition("RISK", "Риск", [new("LOW", "Низкий"), new("HIGH", "Высокий")])).ToArray();
        var rules = DemoScaleDefinition.Rules.SelectMany(r => new[] { "LOW", "HIGH" }.Select(v => new ScaleRule(new Dictionary<string, string>(r.Attributes) { { "RISK", v } }, r.Coefficient))).ToArray();
        var scale = await m.Scales.SaveDefinitionAsync(head, null, new("Three attributes", definitions, rules));
        Assert.AreEqual(8, scale.Options.Count);
    }
    private sealed class Clock(DateTimeOffset now) : TimeProvider
    {
        private DateTimeOffset value = now; public override DateTimeOffset GetUtcNow() => value; public void Advance(TimeSpan span) => value += span;
    }
}
