using Justice.Contracts;
using Justice.Web.Data;
using Justice.Web.Workflow;
using Microsoft.EntityFrameworkCore;

namespace Justice.Web.Application.Statistics;

public sealed class StatisticsScope(JusticeDb db)
{
    public async Task<IQueryable<Account>> ResolveAsync(Account actor, PeriodQuery input, CancellationToken cancellationToken)
    {
        IQueryable<Account> employees = db.Accounts.AsNoTracking().Where(user => user.DepartmentId != null || db.Set<WorkTask>().Any(t => t.EmployeeId == user.Id));
        if (input.DepartmentId.HasValue)
        {
            employees = employees.Where(user =>
                (actor.RolesMask & 8) != 0
                && db.DepartmentAccess.Any(grant =>
                    grant.DirectorId == actor.Id && grant.DepartmentId == user.DepartmentId));
        }
        else
        {
            employees = employees.Where(user =>
                (actor.RolesMask & 1) != 0 && user.Id == actor.Id
                || (actor.RolesMask & 2) != 0 && user.ManagerId == actor.Id);
        }

        if (input.DepartmentId is { } department)
        {
            if (!actor.HasRole(UserRole.Director))
            {
                throw new JusticeException(403, "role_forbidden", "Сводка подразделения доступна руководителю.");
            }

            if (!await db.DepartmentAccess.AnyAsync(grant => grant.DirectorId == actor.Id && grant.DepartmentId == department, cancellationToken))
            {
                throw new JusticeException(403, "SCOPE_FORBIDDEN", "Подразделение недоступно.");
            }

            employees = employees.Where(user => user.DepartmentId == department);
        }

        if (input.EmployeeId is { } employee)
        {
            employees = employees.Where(user => user.Id == employee);
            if (!await employees.AnyAsync(cancellationToken))
            {
                throw new JusticeException(404, "employee_not_found", "Сотрудник недоступен.");
            }
        }

        return employees;
    }
}
