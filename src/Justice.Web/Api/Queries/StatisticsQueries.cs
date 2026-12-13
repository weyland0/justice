using Justice.Contracts;
using Justice.Web.Application.Abstractions;
using Justice.Web.Application.Statistics;
using Justice.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace Justice.Web.Api;

public sealed class StatisticsQueries(JusticeDb db, IAccess access, StatisticsService statistics)
{
    public async Task<StatisticsDto> StatisticsAsync(
        Guid actor,
        DateOnly from,
        DateOnly to,
        Guid? department,
        Guid[]? ids,
        CancellationToken cancellationToken)
    {
        var u = await access.RequireAsync(actor, cancellationToken, UserRole.Employee, UserRole.Manager, UserRole.Director);
        var eligible = Employees(u, department);
        if (department != null && !await db.DepartmentAccess.AnyAsync(x => x.DirectorId == actor && x.DepartmentId == department, cancellationToken))
        {
            throw new JusticeException(403, "SCOPE_FORBIDDEN", "Подразделение недоступно.");
        }

        if (department == null && !u.HasRole(UserRole.Employee) && !u.HasRole(UserRole.Manager))
        {
            throw V1Mapping.Invalid("departmentId");
        }

        if (ids != null)
        {
            if (ids.Length == 0 || await eligible.CountAsync(x => ids.Contains(x.Id), cancellationToken) != ids.Length)
            {
                throw new JusticeException(403, "SCOPE_FORBIDDEN", "Выбран недоступный сотрудник.");
            }
        }

        return await statistics.FilteredStatisticsAsync(actor, new(from, to, null, department), ids, cancellationToken);
    }

    private IQueryable<Account> Employees(Account u, Guid? department = null)
    {
        var q = db.Accounts.AsNoTracking();
        if (department != null)
        {
            return q
            .Where(x => x.DepartmentId == department && (u.RolesMask & 8) != 0 && db.DepartmentAccess.Any(g => g.DirectorId == u.Id && g.DepartmentId == department));
        }

        return q.Where(x => (u.RolesMask & 1) != 0 && x.Id == u.Id || (u.RolesMask & 2) != 0 && x.ManagerId == u.Id);
    }
}
