using System.Text.Json;
using Justice.Contracts;
using Justice.Web.Application.Abstractions;
using Justice.Web.Data;
using Justice.Web.Workflow;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Npgsql;

namespace Justice.Tests;

[TestClass]
public sealed class WorkflowIntegrationTests
{
    private static readonly Guid Manager = Guid.NewGuid();
    private static readonly Guid OtherManager = Guid.NewGuid();
    private static readonly Guid Employee = Guid.NewGuid();
    private static readonly Guid OtherEmployee = Guid.NewGuid();
    private static readonly Guid Scale = Guid.NewGuid();
    private static readonly Guid Option = Guid.NewGuid();
    private readonly TestClock clock = new(new DateTimeOffset(2026, 11, 5, 9, 0, 0, TimeSpan.Zero));
    private readonly string schema = $"workflow_{Guid.NewGuid():N}";
    private string? connection;
    private DbContextOptions<JusticeDb> options = null!;

    [TestInitialize]
    public async Task InitializeAsync()
    {
        var testConnection = Environment.GetEnvironmentVariable("JUSTICE_TEST_CONNECTION");
        if (string.IsNullOrWhiteSpace(testConnection))
            Assert.Inconclusive("Set JUSTICE_TEST_CONNECTION to run the PostgreSQL workflow tests.");

        var credentials = new NpgsqlConnectionStringBuilder(testConnection) { Pooling = false };
        await using var master = new NpgsqlConnection(credentials.ConnectionString);
        await master.OpenAsync();
        await using var create = new NpgsqlCommand($"CREATE SCHEMA \"{schema}\"", master);
        await create.ExecuteNonQueryAsync();

        connection = credentials.ConnectionString;
        credentials.SearchPath = schema;
        options = new DbContextOptionsBuilder<JusticeDb>().UseNpgsql(credentials.ConnectionString).Options;
        await using var db = new JusticeDb(options);
        await db.GetService<IRelationalDatabaseCreator>().CreateTablesAsync();
        db.Accounts.AddRange(
            new Account { Id = Manager, Login = "m1", DisplayName = "Менеджер", Role = UserRole.Manager, Status = AccountStatus.Active },
            new Account { Id = OtherManager, Login = "m2", DisplayName = "Другой менеджер", Role = UserRole.Manager, Status = AccountStatus.Active },
            new Account { Id = Employee, Login = "e1", DisplayName = "Исполнитель", Role = UserRole.Employee, Status = AccountStatus.Active, ManagerId = Manager },
            new Account { Id = OtherEmployee, Login = "e3", DisplayName = "Другой исполнитель", Role = UserRole.Employee, Status = AccountStatus.Active, ManagerId = OtherManager });
        await db.SaveChangesAsync();
    }

    [TestCleanup]
    public async Task CleanupAsync()
    {
        if (connection is null)
            return;

        await using var db = new NpgsqlConnection(connection);
        await db.OpenAsync();
        await using var drop = new NpgsqlCommand($"DROP SCHEMA \"{schema}\" CASCADE", db);
        await drop.ExecuteNonQueryAsync();
    }

    [TestMethod]
    public async Task AssignValidatesTextAndEmployeeScope()
    {
        var request = new AssignTaskRequest(Employee, new string('я', 200), "Описание", "Результат", Option);
        var assigned = await Call(service => service.AssignAsync(Manager, request));

        Assert.AreEqual(WorkStatus.Assigned, assigned.Status);
        Assert.AreEqual(Employee, assigned.EmployeeId);
        Assert.AreEqual(Scale, assigned.ScaleVersionId);
        Assert.AreEqual(1.5m, assigned.Coefficient);
        Assert.AreEqual(1, (await Call(service => service.ListAsync(Employee))).Count);
        Assert.AreEqual(0, (await Call(service => service.ListAsync(OtherEmployee))).Count);

        var missing = await Denied(404, () => Call(service => service.AssignAsync(Manager,
            request with
            {
                EmployeeId = OtherEmployee
            })));
        Assert.AreEqual("not_found", missing.Error.Code);
        await Denied(404, () => Call(service => service.GetAsync(OtherEmployee, assigned.Id)));
        foreach (var invalid in new[] { "", "   ", new string('я', 201) })
        {
            var validation = await Denied(400, () => Call(service => service.AssignAsync(Manager,
                request with
                {
                    Title = invalid
                })));
            Assert.AreEqual("title", validation.Error.Field);
        }

        Assert.AreEqual(1, (await Call(service => service.ListAsync(Manager))).Count);
    }

    [TestMethod]
    public async Task TimerRemainsServerAuthoritativeAndReplaysOriginalResponse()
    {
        var first = await AssignAsync();
        var second = await AssignAsync();
        var start = new TimerCommandRequest(TimerAction.Start, Guid.NewGuid()) { Version = first.Version };
        var started = await Call(service => service.TimerAsync(Employee, first.Id, start));
        clock.Advance(TimeSpan.FromMinutes(10));
        var reconnected = await Call(service => service.GetAsync(Manager, first.Id));
        Assert.AreEqual(started.Timer.ActiveSince, reconnected.Timer.ActiveSince);
        Assert.AreNotEqual(started.Timer.ServerNow, reconnected.Timer.ServerNow);
        var replay = await Call(service => service.TimerAsync(Employee, first.Id, start));
        Assert.AreEqual(started.Version, replay.Version);
        Assert.AreEqual(started.Timer, replay.Timer);
        Assert.AreEqual(1, replay.Intervals.Count);
        await Denied(409, () => Call(service => service.TimerAsync(Employee, first.Id,
            start with
            {
                Action = TimerAction.Pause
            })));
        await Denied(409, () => RunTimerAsync(second.Id, TimerAction.Start));

        clock.Advance(TimeSpan.FromMinutes(50));
        var paused = await RunTimerAsync(first.Id, TimerAction.Pause);
        Assert.AreEqual(TimerState.Paused, paused.Timer.State);
        Assert.IsNull(paused.Timer.ActiveSince);
        clock.Advance(TimeSpan.FromMinutes(30));
        await RunTimerAsync(first.Id, TimerAction.Resume);
        clock.Advance(TimeSpan.FromHours(1));
        var finished = await RunTimerAsync(first.Id, TimerAction.Finish);

        Assert.AreEqual(WorkStatus.InProgress, finished.Status);
        Assert.AreEqual(TimerState.Finished, finished.Timer.State);
        Assert.AreEqual(7200L, finished.Timer.AccumulatedSeconds);
        Assert.AreEqual(2, finished.Intervals.Count);
        Assert.IsNull(finished.Timer.ActiveSince);

        await using var db = new JusticeDb(options);
        var audit = await db.Audit.Where(entry => entry.Action.StartsWith("timer_")).OrderBy(entry => entry.OccurredAt)
            .ToArrayAsync();
        CollectionAssert.AreEqual(new[] { "timer_started", "timer_paused", "timer_resumed", "timer_finished" },
            audit.Select(entry => entry.Action).ToArray());
        Assert.IsTrue(audit.All(entry => entry.ActorId == Employee && entry.Target == first.Id.ToString("D")
            && entry.OccurredAt.Offset == TimeSpan.Zero));
        using var startAudit = JsonDocument.Parse(audit[0].Details);
        var details = startAudit.RootElement;
        Assert.AreEqual(start.RequestId, details.GetProperty("requestId").GetGuid());
        Assert.AreEqual(first.Id, details.GetProperty("taskId").GetGuid());
        Assert.AreEqual(finished.Intervals[0].Id, details.GetProperty("intervalId").GetGuid());
        Assert.AreEqual("Assigned", details.GetProperty("transition").GetProperty("fromStatus").GetString());
        Assert.AreEqual("InProgress", details.GetProperty("transition").GetProperty("toStatus").GetString());
        using var finishAudit = JsonDocument.Parse(audit[3].Details);
        Assert.AreEqual(finished.Intervals[1].Id, finishAudit.RootElement.GetProperty("intervalId").GetGuid());
        Assert.AreEqual("Finished", finishAudit.RootElement.GetProperty("transition").GetProperty("toTimer").GetString());
    }

    [TestMethod]
    public async Task ConcurrentStartsKeepOneOpenIntervalPerEmployee()
    {
        var first = await AssignAsync();
        var second = await AssignAsync();

        async Task<int> Attempt(Guid taskId)
        {
            try
            {
                await RunTimerAsync(taskId, TimerAction.Start);
                return 200;
            }
            catch (JusticeException exception)
            {
                return exception.StatusCode;
            }
        }

        var results = await Task.WhenAll(Attempt(first.Id), Attempt(second.Id));
        CollectionAssert.AreEquivalent(new[] { 200, 409 }, results);
        await using var db = new JusticeDb(options);
        Assert.AreEqual(1, await db.Set<WorkInterval>().CountAsync(interval => interval.End == null));
        Assert.AreEqual(1, await db.Audit.CountAsync(entry => entry.Action == "timer_started"));
    }

    [TestMethod]
    public async Task ReportsKeepRevisionsAndAcceptanceFreezesTime()
    {
        var task = await AssignAsync();
        var started = await RunTimerAsync(task.Id, TimerAction.Start);
        var report = new SubmitReportRequest("Готово", null, started.Version, Guid.NewGuid());
        await Denied(400, () => Call(service => service.SubmitAsync(Employee, task.Id, report with { Text = " " })));
        await Denied(409, () => Call(service => service.SubmitAsync(Employee, task.Id, report)));

        clock.Advance(TimeSpan.FromHours(2));
        var finished = await RunTimerAsync(task.Id, TimerAction.Finish);
        report = report with
        {
            Version = finished.Version,
            Link = "https://example.test/work"
        };
        var first = await Call(service => service.SubmitAsync(Employee, task.Id, report));
        Assert.AreEqual(WorkStatus.InReview, first.Status);
        var replay = await Call(service => service.SubmitAsync(Employee, task.Id, report));
        Assert.AreEqual(first.Reports.Single().Id, replay.Reports.Single().Id);

        var review = new ReviewReportRequest(first.Reports[0].Id, ReviewDecision.Return, null,
            first.Version, Guid.NewGuid());
        await Denied(400, () => Call(service => service.ReviewAsync(Manager, task.Id, review)));
        var returned = await Call(service => service.ReviewAsync(Manager, task.Id, review with { Comment = "Дополните результат" }));
        Assert.AreEqual(WorkStatus.ChangesRequested, returned.Status);
        Assert.AreEqual("Дополните результат", returned.Reports[0].Comment);

        var second = await Call(service => service.SubmitAsync(Employee, task.Id,
            new SubmitReportRequest("Результат дополнен", null, returned.Version, Guid.NewGuid())));
        Assert.AreEqual(2, second.Reports.Count);
        await Denied(409, () => Call(service => service.ReviewAsync(Manager, task.Id,
            new ReviewReportRequest(first.Reports[0].Id, ReviewDecision.Accept, null, second.Version, Guid.NewGuid()))));

        var accept = new ReviewReportRequest(second.Reports[1].Id, ReviewDecision.Accept, null,
            second.Version, Guid.NewGuid());
        var accepted = await Call(service => service.ReviewAsync(Manager, task.Id, accept));
        await Call(service => service.ReviewAsync(Manager, task.Id, accept));
        Assert.AreEqual(WorkStatus.Accepted, accepted.Status);
        Assert.AreEqual<decimal?>(2m, accepted.ActualHours);
        Assert.AreEqual<decimal?>(3m, accepted.WeightedHours);
        Assert.AreEqual(ReviewDecision.Return, accepted.Reports[0].Decision);
        Assert.AreEqual(ReviewDecision.Accept, accepted.Reports[1].Decision);
        var interval = accepted.Intervals.Single();
        await Denied(409, () => Call(service => service.CorrectAsync(Manager, task.Id,
            new CorrectIntervalRequest(interval.Id, interval.Start, interval.Start.AddHours(1),
                "Повторная правка недоступна", interval.Version)
            {
                RequestId = Guid.NewGuid()
            })));

        await using var db = new JusticeDb(options);
        var audit = await db.Audit.Where(entry => entry.Action.StartsWith("report_")).ToArrayAsync();
        CollectionAssert.AreEquivalent(new[] { "report_submitted", "report_submitted", "report_returned", "report_accepted" },
            audit.Select(entry => entry.Action).ToArray());
        Assert.IsTrue(audit.All(entry => entry.Target == task.Id.ToString("D") && entry.OccurredAt.Offset == TimeSpan.Zero));
        var returns = audit.Single(entry => entry.Action == "report_returned");
        Assert.AreEqual(Manager, returns.ActorId);
        using var returnedDetails = JsonDocument.Parse(returns.Details);
        Assert.AreEqual(first.Reports[0].Id, returnedDetails.RootElement.GetProperty("reportId").GetGuid());
        Assert.AreEqual(1, returnedDetails.RootElement.GetProperty("revision").GetInt32());
        Assert.AreEqual("Дополните результат", returnedDetails.RootElement.GetProperty("reason").GetString());
        var acceptance = audit.Single(entry => entry.Action == "report_accepted");
        Assert.AreEqual(Manager, acceptance.ActorId);
        using var acceptedDetails = JsonDocument.Parse(acceptance.Details);
        Assert.AreEqual(second.Reports[1].Id, acceptedDetails.RootElement.GetProperty("reportId").GetGuid());
        Assert.AreEqual("Accepted", acceptedDetails.RootElement.GetProperty("transition").GetProperty("toStatus").GetString());
    }

    [TestMethod]
    public async Task FailedAcceptanceLeavesReportAndTaskInReviewAndAllowsRetry()
    {
        var task = await AssignAsync();
        await RunTimerAsync(task.Id, TimerAction.Start);
        clock.Advance(TimeSpan.FromHours(2));
        var stopped = await RunTimerAsync(task.Id, TimerAction.Finish);
        var submitted = await Call(service => service.SubmitAsync(Employee, task.Id,
            new SubmitReportRequest("Результат готов", null, stopped.Version, Guid.NewGuid())));
        var review = new ReviewReportRequest(submitted.Reports[0].Id, ReviewDecision.Accept,
            null, submitted.Version, Guid.NewGuid());

        await using var db = new JusticeDb(options);
        await db.Database.ExecuteSqlRawAsync(
            """ALTER TABLE "WorkTasks" ADD CONSTRAINT "TestAcceptanceFailure" CHECK ("Status" <> 4)""");
        await Assert.ThrowsExceptionAsync<DbUpdateException>(
            () => Call(service => service.ReviewAsync(Manager, task.Id, review)));
        var rolledBack = await Call(service => service.GetAsync(Manager, task.Id));
        Assert.AreEqual(WorkStatus.InReview, rolledBack.Status);
        Assert.IsNull(rolledBack.Reports[0].Decision);
        Assert.IsNull(rolledBack.AcceptedAt);
        Assert.AreEqual(submitted.Version, rolledBack.Version);
        Assert.IsFalse(await db.Audit.AnyAsync(entry => entry.Action == "report_accepted"));
        Assert.IsFalse(await db.RequestReceipts.AnyAsync(entry => entry.RequestId == review.RequestId));

        await db.Database.ExecuteSqlRawAsync("""ALTER TABLE "WorkTasks" DROP CONSTRAINT "TestAcceptanceFailure" """);
        var retried = await Call(service => service.ReviewAsync(Manager, task.Id, review));
        Assert.AreEqual(WorkStatus.Accepted, retried.Status);
        Assert.AreEqual(3m, retried.WeightedHours);
        Assert.AreEqual(1, await db.Audit.CountAsync(entry => entry.Action == "report_accepted"));
    }

    [TestMethod]
    public async Task ManagerCanCloseOpenIntervalAndAuditPreviousValues()
    {
        var task = await AssignAsync();
        var started = await RunTimerAsync(task.Id, TimerAction.Start);
        clock.Advance(TimeSpan.FromHours(3));

        var interval = started.Intervals.Single();
        var correction = new CorrectIntervalRequest(interval.Id, interval.Start, interval.Start.AddHours(2),
            "Подтверждённое окончание после сбоя", interval.Version)
        {
            RequestId = Guid.NewGuid(),
            CloseOpen = true
        };
        await Denied(403, () => Call(service => service.CorrectAsync(Employee, task.Id, correction)));
        await Denied(404, () => Call(service => service.CorrectAsync(OtherManager, task.Id, correction)));
        await Denied(400, () => Call(service => service.CorrectAsync(Manager, task.Id, correction with { Reason = "" })));
        var corrected = await Call(service => service.CorrectAsync(Manager, task.Id, correction));
        Assert.AreEqual(TimerState.Finished, corrected.Timer.State);
        Assert.AreEqual(7200L, corrected.Timer.AccumulatedSeconds);
        Assert.AreEqual(interval.Version + 1, corrected.Intervals.Single().Version);
        await Denied(409, () => Call(service => service.CorrectAsync(Manager, task.Id, correction with { RequestId = Guid.NewGuid() })));

        var other = await AssignAsync();
        var otherStarted = await RunTimerAsync(other.Id, TimerAction.Start);
        clock.Advance(TimeSpan.FromMinutes(5));
        var overlapping = correction with
        {
            End = otherStarted.Timer.ActiveSince!.Value.AddMinutes(1),
            Version = corrected.Intervals.Single().Version,
            RequestId = Guid.NewGuid(),
            CloseOpen = false
        };
        await Denied(409, () => Call(service => service.CorrectAsync(Manager, task.Id, overlapping)));

        await using var db = new JusticeDb(options);
        var entry = await db.Audit.SingleAsync(entry => entry.Action == "interval_corrected");
        Assert.AreEqual(Manager, entry.ActorId);
        using var details = JsonDocument.Parse(entry.Details);
        Assert.AreEqual(JsonValueKind.Null, details.RootElement.GetProperty("previous").GetProperty("End").ValueKind);
        Assert.AreEqual(correction.End, details.RootElement.GetProperty("current").GetProperty("End").GetDateTimeOffset());
    }

    private Task<WorkTaskDto> AssignAsync() => Call(service => service.AssignAsync(Manager,
        new AssignTaskRequest(Employee, "Задача", "Описание", "Результат", Option)));

    private async Task<WorkTaskDto> RunTimerAsync(Guid taskId, TimerAction action)
    {
        var current = await Call(service => service.GetAsync(Employee, taskId));
        return await Call(service => service.TimerAsync(Employee, taskId, new(action, Guid.NewGuid())
        {
            Version = current.Version,
            IntervalId = current.Intervals.SingleOrDefault(x => x.End == null)?.Id
        }));
    }

    private async Task<T> Call<T>(Func<IWorkflow, Task<T>> action)
    {
        await using var db = new JusticeDb(options);
        return await action(TestServices.Workflow(db, new TestAccess(db), new TestScale(), clock));
    }

    private static async Task<JusticeException> Denied(int statusCode, Func<Task> action)
    {
        var error = await Assert.ThrowsExceptionAsync<JusticeException>(action);
        Assert.AreEqual(statusCode, error.StatusCode, error.Message);
        return error;
    }

    private sealed class TestClock(DateTimeOffset now) : TimeProvider
    {
        private DateTimeOffset value = now;
        public override DateTimeOffset GetUtcNow() => value;
        public void Advance(TimeSpan span) => value += span;
    }

    private sealed class TestAccess(JusticeDb db) : IAccess
    {
        public async Task<Account> RequireAsync(Guid actor, CancellationToken cancellationToken,
            params UserRole[] roles)
        {
            var account = await db.Accounts.AsNoTracking().SingleAsync(account => account.Id == actor,
                cancellationToken);
            if (!roles.Contains(account.Role))
                throw new JusticeException(403, "forbidden", "Недоступно для этой роли.");
            return account;
        }
    }

    private sealed class TestScale : IScaleSelection
    {
        public Task<SelectedScale> SelectAsync(Guid optionId, DateTimeOffset at, CancellationToken cancellationToken)
        {
            Assert.AreEqual(Option, optionId);
            return Task.FromResult(new SelectedScale(Scale, 1.5m));
        }
    }
}
