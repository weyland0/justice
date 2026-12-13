using Justice.Contracts;
using Justice.Web.Application.Accounts;
using Justice.Web.Data;
using Justice.Web.Infrastructure.Authentication;
using Justice.Web.Infrastructure.Time;
using Justice.Web.Workflow;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Configuration;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Npgsql;

namespace Justice.Tests;

[TestClass]
public sealed class ManagementIntegrationTests
{
    private readonly string schema = $"management_{Guid.NewGuid():N}";
    private readonly TimeProvider clock = new TestClock(new DateTimeOffset(2026, 11, 5, 9, 0, 0, TimeSpan.Zero));
    private readonly CompanyTime company = new(new ConfigurationBuilder().Build());
    private readonly Guid admin = Guid.NewGuid();
    private readonly Guid manager = Guid.NewGuid();
    private readonly Guid employee = Guid.NewGuid();
    private readonly Guid director = Guid.NewGuid();
    private readonly Guid department = Guid.NewGuid();
    private string? connection;
    private DbContextOptions<JusticeDb> options = null!;

    [TestInitialize]
    public async Task InitializeAsync()
    {
        var testConnection = Environment.GetEnvironmentVariable("JUSTICE_TEST_CONNECTION");
        if (string.IsNullOrWhiteSpace(testConnection))
            Assert.Inconclusive("Set JUSTICE_TEST_CONNECTION to run the PostgreSQL management tests.");
        var builder = new NpgsqlConnectionStringBuilder(testConnection) { Pooling = false };
        connection = builder.ConnectionString;
        await ExecuteAsync($"CREATE SCHEMA \"{schema}\"");
        builder.SearchPath = schema;
        options = new DbContextOptionsBuilder<JusticeDb>().UseNpgsql(builder.ConnectionString).Options;
        await using var db = new JusticeDb(options);
        await db.GetService<IRelationalDatabaseCreator>().CreateTablesAsync();
        db.Departments.Add(new Department { Id = department, Name = "Разработка" });
        db.Accounts.AddRange(
            new Account { Id = admin, Login = "a1", DisplayName = "Администратор", Role = UserRole.Administrator, Status = AccountStatus.Active },
            new Account { Id = manager, Login = "m1", DisplayName = "Менеджер", Role = UserRole.Manager, Status = AccountStatus.Active },
            new Account { Id = director, Login = "r1", DisplayName = "Руководитель", Role = UserRole.Director, Status = AccountStatus.Active, DepartmentId = department },
            new Account { Id = employee, Login = "e1", DisplayName = "Исполнитель", Role = UserRole.Employee, Status = AccountStatus.Active, ManagerId = manager, DepartmentId = department });
        db.DepartmentAccess.Add(new DepartmentAccess { DirectorId = director, DepartmentId = department });
        await db.SaveChangesAsync();
    }

    [TestCleanup]
    public async Task CleanupAsync()
    {
        if (connection is not null)
            await ExecuteAsync($"DROP SCHEMA \"{schema}\" CASCADE");
    }

    [TestMethod]
    public async Task RegistrationAndBlockingRevokeAnExistingApiSession()
    {
        const string testPassword = "Justice-test-only-7960";
        await using var db = new JusticeDb(options);
        var accounts = Accounts(db);
        var sessions = new ApiSessions(db, clock, company);
        var request = new RegistrationRequest("New.Employee", "Новый исполнитель", testPassword) { PasswordConfirmation = testPassword };
        var login = new LoginRequest("new.employee", testPassword);
        await accounts.RegisterAsync(request);
        await StatusAsync(401, () => accounts.SignInAsync(login));
        await StatusAsync(409, () => accounts.RegisterAsync(request));
        db.ChangeTracker.Clear();
        var pending = (await accounts.ListAccountsAsync(admin)).Single(user => user.Login == login.Login);
        await accounts.UpdateAsync(admin, pending.Id, new UpdateAccountRequest(AccountStatus.Active, UserRole.Employee, department, manager));
        var active = await accounts.SignInAsync(login);
        var session = await sessions.StartAsync(active, default);
        Assert.IsNotNull(await sessions.FindAsync(session.AccessToken, default));

        await accounts.UpdateAsync(admin, pending.Id, new UpdateAccountRequest(AccountStatus.Blocked, UserRole.Employee, department, manager) { Version = active.Version });
        Assert.IsNull(await sessions.FindAsync(session.AccessToken, default));
        Assert.AreEqual(2, (await accounts.AccessAuditAsync(admin)).Count);
        Assert.IsFalse(await db.Accounts.AnyAsync(user => user.PasswordHash == testPassword));
    }

    [TestMethod]
    public async Task PeriodBoundariesAndPaymentHistoryKeepTheOriginalSnapshot()
    {
        var from = new DateOnly(2026, 11, 1);
        var to = from.AddMonths(1);
        var period = new PeriodQuery(from, to, employee);
        var start = company.StartOfDay(from);
        var end = company.StartOfDay(to);

        await using var db = new JusticeDb(options);
        var service = Management(db);
        db.AddRange(AcceptedTask("Начальная граница", start, 2, 1.5m),
            AcceptedTask("Обычная задача", start.AddDays(1), 3, 1),
            AcceptedTask("Конечная граница", end, 100, 1),
            AcceptedTask("До начала", start.AddTicks(-10), 100, 1));
        await db.SaveChangesAsync();

        var statistics = await service.Statistics.StatisticsAsync(manager, period);
        Assert.AreEqual(2, statistics.TaskCount);
        Assert.AreEqual(5m, statistics.ActualHours);
        Assert.AreEqual(6m, statistics.WeightedHours);
        Assert.AreEqual(0, (await service.Statistics.StatisticsAsync(employee, new PeriodQuery(to.AddMonths(2), to.AddMonths(3)))).TaskCount);
        Assert.AreEqual(6m, (await service.Statistics.StatisticsAsync(director, period with
        {
            DepartmentId = department
        })).WeightedHours);
        var workflow = TestServices.Workflow(db, Accounts(db), service, clock);
        Assert.AreEqual(WorkStatus.Accepted, (await workflow.GetAsync(director, statistics.Tasks[0].TaskId)).Status);

        var request = new SavePaymentRequest(employee, from, to, 30000m, 3000m, "Принятые задачи", null, Guid.NewGuid()) { StatisticsRevision = statistics.Revision };
        var first = await service.Payments.SavePaymentAsync(manager, request);
        var replay = await service.Payments.SavePaymentAsync(manager, request);
        Assert.AreEqual(first.Id, replay.Id);
        Assert.AreEqual(1, replay.History.Count);
        await StatusAsync(409, () => service.Payments.SavePaymentAsync(manager, request with { Bonus = 3500m }));
        await StatusAsync(403, () => service.Payments.SavePaymentAsync(admin, request));

        db.Add(AcceptedTask("После решения", start.AddDays(2), 1, 2));
        await db.SaveChangesAsync();
        var revised = await service.Payments.SavePaymentAsync(manager, request with
        {
            Version = first.Current.Version,
            RequestId = Guid.NewGuid(),
            Bonus = 3500m,
            StatisticsRevision = (await service.Statistics.StatisticsAsync(manager, period)).Revision
        });
        Assert.AreEqual(8m, revised.Current.Statistics.WeightedHours);
        Assert.AreEqual(6m, revised.History[1].Statistics.WeightedHours);
        Assert.AreEqual(6m, (await service.Payments.SavePaymentAsync(manager, request)).Current.Statistics.WeightedHours);
        Assert.AreEqual(1, (await service.Payments.ListPaymentsAsync(employee, period)).Count);
    }

    [TestMethod]
    public async Task SimultaneousPaymentRequestsWithSameIdCannotCreateTwoDecisions()
    {
        var otherEmployee = Guid.NewGuid();
        await using (var setup = new JusticeDb(options))
        {
            setup.Accounts.Add(new Account
            {
                Id = otherEmployee,
                Login = "e2",
                DisplayName = "Другой исполнитель",
                Role = UserRole.Employee,
                Status = AccountStatus.Active,
                ManagerId = manager,
                DepartmentId = department
            });
            await setup.SaveChangesAsync();
        }

        var today = new DateOnly(2026, 11, 1);
        var input = new SavePaymentRequest(employee, today, today.AddMonths(1), 30000m, null,
            "Проверка конкурирующих запросов", null, Guid.NewGuid())
        {
            StatisticsRevision = (await Management(new JusticeDb(options)).Statistics.StatisticsAsync(manager, new(today, today.AddMonths(1), employee))).Revision
        };

        async Task<string> Save(SavePaymentRequest request)
        {
            await using var db = new JusticeDb(options);
            try
            {
                await Management(db).Payments.SavePaymentAsync(manager, request);
                return "saved";
            }
            catch (JusticeException exception)
            {
                Assert.AreEqual(409, exception.StatusCode);
                return exception.Error.Code;
            }
        }

        var results = await Task.WhenAll(Save(input), Save(input with
        {
            EmployeeId = otherEmployee,
            StatisticsRevision = (await Management(new JusticeDb(options)).Statistics.StatisticsAsync(manager, new(today, today.AddMonths(1), otherEmployee))).Revision
        }));
        CollectionAssert.AreEquivalent(new[] { "saved", "IDEMPOTENCY_CONFLICT" }, results);
        await using var verification = new JusticeDb(options);
        Assert.AreEqual(1, await verification.Set<Payment>().CountAsync());
    }

    [TestMethod]
    public async Task ApprovedScalesTakeEffectAtTheirRecordedStart()
    {
        await using var db = new JusticeDb(options);
        var service = Management(db);
        var start = clock.GetUtcNow();
        var initial = await service.Scales.CreateScaleAsync(director, new CreateScaleRequest("S1", [new("Типовая", "Базовая", 1m), new("Новая", "Базовая", 1.5m), new("Типовая", "Повышенная", 1.5m), new("Новая", "Повышенная", 1.75m)]));
        await service.Scales.PublishScaleAsync(director, initial.Id, new PublishScaleRequest(start));
        var future = await service.Scales.CreateScaleAsync(director, new CreateScaleRequest("S2", [new("Типовая", "Базовая", 1m), new("Новая", "Базовая", 2m), new("Типовая", "Повышенная", 1.5m), new("Новая", "Повышенная", 1.75m)]));
        var effective = start.AddDays(1);
        await service.Scales.PublishScaleAsync(director, future.Id, new PublishScaleRequest(effective));

        Assert.AreEqual(initial.Id, (await service.Scales.ActiveScaleAsync(manager)).Id);
        Assert.AreEqual(1.5m, (await service.SelectAsync(initial.Options.Single(x => x.Novelty == "NEW" && x.Qualification == "BASIC").Id, effective.AddSeconds(-1), default)).Coefficient);
        Assert.AreEqual(2m, (await service.SelectAsync(future.Options.Single(x => x.Novelty == "NEW" && x.Qualification == "BASIC").Id, effective, default)).Coefficient);
        await StatusAsync(409, () => service.SelectAsync(initial.Options.Single(x => x.Novelty == "NEW" && x.Qualification == "BASIC").Id, effective, default));
        await StatusAsync(400, () => service.Scales.CreateScaleAsync(director,
            new CreateScaleRequest("Ошибочная", [new("Новая", "Базовая", 0m)])));
        var other = await service.Scales.CreateScaleAsync(director, new CreateScaleRequest("S3", [new("Типовая", "Базовая", 1m), new("Новая", "Базовая", 3m), new("Типовая", "Повышенная", 1.5m), new("Новая", "Повышенная", 1.75m)]));
        await StatusAsync(409, () => service.Scales.PublishScaleAsync(director, other.Id, new PublishScaleRequest(effective)));
    }

    private WorkTask AcceptedTask(string title, DateTimeOffset at, decimal hours, decimal factor) => new()
    {
        Id = Guid.NewGuid(),
        EmployeeId = employee,
        ManagerId = manager,
        Title = title,
        Description = "Контрольные данные",
        ExpectedResult = "Контрольный результат",
        ScaleVersionId = Guid.NewGuid(),
        ScaleOptionId = Guid.NewGuid(),
        Coefficient = factor,
        Status = WorkStatus.Accepted,
        TimerState = TimerState.Finished,
        CreatedAt = at.AddDays(-1),
        AcceptedAt = at,
        ActualHours = hours,
        WeightedHours = hours * factor,
        ActualMilliseconds = (long)(hours * 3600000),
        WeightedMilliseconds = hours * 3600000 * factor
    };

    private AccountsService Accounts(JusticeDb db) => new(db, new PasswordHasher<Account>(), clock);
    private TestServices Management(JusticeDb db) => new(db, Accounts(db), clock, company);

    private async Task ExecuteAsync(string sql)
    {
        await using var db = new NpgsqlConnection(connection);
        await db.OpenAsync();
        await using var command = new NpgsqlCommand(sql, db);
        await command.ExecuteNonQueryAsync();
    }

    private static async Task StatusAsync(int code, Func<Task> action)
    {
        var exception = await Assert.ThrowsExceptionAsync<JusticeException>(action);
        Assert.AreEqual(code, exception.StatusCode);
    }

    private sealed class TestClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
