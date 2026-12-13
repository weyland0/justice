using Justice.Contracts;
using Justice.Web.Application.Abstractions;
using Justice.Web.Application.Common;
using Justice.Web.Application.Payments;
using Justice.Web.Application.Scales;
using Justice.Web.Application.Statistics;
using Justice.Web.Application.Tasks;
using Justice.Web.Data;
using Justice.Web.Infrastructure.Time;

namespace Justice.Tests;

internal sealed class TestServices : IScaleSelection
{
    public ScaleService Scales
    {
        get;
    }
    public StatisticsService Statistics
    {
        get;
    }
    public PaymentService Payments
    {
        get;
    }
    public TestServices(JusticeDb db, IAccess access, TimeProvider clock, CompanyTime company)
    {
        var audit = new ManagementAudit(db, clock);
        var scope = new StatisticsScope(db);
        Scales = new ScaleService(db, access, clock, audit);
        Statistics = new StatisticsService(db, access, company, scope);
        Payments = new PaymentService(db, access, clock, Statistics, scope, audit);
    }
    public Task<SelectedScale> SelectAsync(Guid optionId, DateTimeOffset at, CancellationToken cancellationToken)
    {
        return Scales.SelectAsync(optionId, at, cancellationToken);
    }
    public static IWorkflow Workflow(JusticeDb db, IAccess access, IScaleSelection scales, TimeProvider clock)
    {
        var storage = new TaskStorage(db);
        var executor = new TaskMutationExecutor(db, access, storage, clock);
        return new TaskWorkflowService(
            new TaskQueryService(db, access, storage, clock),
            new TaskAssignmentService(db, access, scales, storage, clock),
            new TaskTimerService(db, executor),
            new TaskReportService(db, executor),
            new TaskIntervalService(db, executor));
    }
}
