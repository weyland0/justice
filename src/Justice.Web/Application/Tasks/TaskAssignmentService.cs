using System.Data;
using System.Text.Json;
using Justice.Contracts;
using Justice.Web.Application.Abstractions;
using Justice.Web.Application.Common;
using Justice.Web.Data;
using Justice.Web.Workflow;
using Microsoft.EntityFrameworkCore;

namespace Justice.Web.Application.Tasks;

/// <summary>Назначает задачу и фиксирует действующую сложность. Не управляет таймером или отчетами.</summary>
public sealed class TaskAssignmentService(
    JusticeDb db,
    IAccess access,
    IScaleSelection scales,
    TaskStorage storage,
    TimeProvider clock)
{
    public async Task<WorkTaskDto> AssignAsync(Guid actor, AssignTaskRequest input, CancellationToken cancellationToken = default)
    {
        var manager = await access.RequireAsync(actor, cancellationToken, UserRole.Manager);
        var title = WorkflowRules.RequiredText(input.Title, "title", "Название", 200);
        var description = WorkflowRules.RequiredText(input.Description, "description", "Описание", 4000);
        var expectedResult = WorkflowRules.RequiredText(input.ExpectedResult, "expectedResult", "Ожидаемый результат", 4000);
        await using var transaction = await db.BeginUnitAsync(IsolationLevel.ReadCommitted, cancellationToken);
        var eligible = db.Accounts.AsNoTracking()
        .Where(employee => employee.Id == input.EmployeeId && employee.ManagerId == manager.Id && (employee.RolesMask & 1) != 0 && employee.Status == AccountStatus.Active);
        if (!await eligible.AnyAsync(cancellationToken))
        {
            throw WorkflowRules.Missing();
        }

        await storage.LockEmployeeAsync(input.EmployeeId, cancellationToken);
        var employee = await eligible.SingleOrDefaultAsync(cancellationToken) ?? throw WorkflowRules.Missing();
        var now = TimestampPrecision.Milliseconds(clock.GetUtcNow());
        var scale = await scales.SelectAsync(input.ScaleOptionId, now, cancellationToken);
        var task = new WorkTask
        {
            Id = Guid.NewGuid(),
            EmployeeId = employee.Id,
            ManagerId = manager.Id,
            Title = title,
            Description = description,
            ExpectedResult = expectedResult,
            ScaleVersionId = scale.ScaleId,
            ScaleOptionId = input.ScaleOptionId,
            Coefficient = scale.Coefficient,
            AttributesJson = scale.AttributesJson,
            Status = WorkStatus.Assigned,
            TimerState = TimerState.Idle,
            CreatedAt = now
        };
        db.Set<WorkTask>().Add(task);
        db.Audit.Add(new AuditEntry
        {
            ActorId = manager.Id,
            OccurredAt = now,
            Area = "workflow",
            Action = "assigned",
            Target = task.Id.ToString("D"),
            Details = JsonSerializer.Serialize(new
            {
                before = (object?)null,
                after = new
                {
                    task.EmployeeId,
                    task.Title,
                    task.Description,
                    task.ExpectedResult,
                    task.AttributesJson,
                    task.ScaleVersionId,
                    task.ScaleOptionId,
                    task.Coefficient
                }
            })
        });
        await storage.SaveAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return TaskMapping.ToDto(task, now, employee.DisplayName);
    }
}
