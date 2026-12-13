using System.Data;
using Justice.Contracts;
using Justice.Web.Workflow;
using Microsoft.EntityFrameworkCore;

namespace Justice.Web.Data;

/// <summary>Запросы и блокировки PostgreSQL для задач; правила переходов состояний здесь не задаются.</summary>
public sealed class TaskStorage(JusticeDb db)
{
    public IQueryable<WorkTask> Details()
    {
        return db.Set<WorkTask>().Include(task => task.Employee).Include(task => task.Intervals).Include(task => task.Reports).AsSplitQuery();
    }

    public IQueryable<WorkTask> Scoped(IQueryable<WorkTask> query, Account user)
    {
        return query.Where(task =>
            (user.RolesMask & 1) != 0 && task.EmployeeId == user.Id
            || (user.RolesMask & 2) != 0 && task.Employee.ManagerId == user.Id
            || (user.RolesMask & 8) != 0
                && task.Status == WorkStatus.Accepted
                && db.DepartmentAccess.Any(scope =>
                    scope.DirectorId == user.Id && scope.DepartmentId == task.Employee.DepartmentId));
    }

    public Task LockEmployeeAsync(Guid id, CancellationToken cancellationToken)
    {
        return db.Database.ExecuteSqlInterpolatedAsync($"SELECT \"Id\" FROM \"Accounts\" WHERE \"Id\" = {id} FOR UPDATE", cancellationToken);
    }

    public async Task SaveAsync(CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw WorkflowRules.Conflict("stale_version", "Запись уже изменилась. Обновите данные и повторите действие.");
        }
    }
}
