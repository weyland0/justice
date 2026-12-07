using Justice.Contracts;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Justice.Web.Data;

internal static class DatabaseBootstrap
{
    public static async Task InitializeAsync(IServiceProvider services, IConfiguration configuration, bool development)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<JusticeDb>();
        var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<Account>>();
        await db.Database.MigrateAsync();
        if (await db.Accounts.AnyAsync())
            return;

        if (development && configuration["Demo:Password"] is { Length: >= 8 } demoPassword)
        {
            await CreateDemoAsync(db, hasher, demoPassword);
            return;
        }

        var password = configuration["Bootstrap:AdminPassword"];
        if (password is not { Length: >= 8 and <= 200 })
            throw new InvalidOperationException("Для первой установки задайте Bootstrap__AdminPassword (8–200 символов).");
        var departments = configuration.GetSection("Bootstrap:Departments").Get<string[]>()
            ?? ["Основное подразделение"];
        db.Departments.AddRange(departments.Select(name => name.Trim()).Where(name => name.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase).Select(name => new Department { Id = Guid.NewGuid(), Name = name }));
        db.Accounts.Add(CreateAccount(hasher, "admin", "Администратор Justice", UserRole.Administrator, password));
        await db.SaveChangesAsync();
    }

    private static async Task CreateDemoAsync(JusticeDb db, IPasswordHasher<Account> hasher, string password)
    {
        var development = new Department { Id = Guid.NewGuid(), Name = "Разработка" };
        var operations = new Department { Id = Guid.NewGuid(), Name = "Поддержка" };
        db.Departments.AddRange(development, operations);
        var admin = CreateAccount(hasher, "a1", "А1 · Администратор", UserRole.Administrator, password);
        var manager1 = CreateAccount(hasher, "m1", "М1 · Менеджер", UserRole.Manager, password, development.Id);
        var manager2 = CreateAccount(hasher, "m2", "М2 · Менеджер", UserRole.Manager, password, operations.Id);
        var director = CreateAccount(hasher, "r1", "Р1 · Руководитель", UserRole.Director, password, development.Id);
        db.Accounts.AddRange(admin, manager1, manager2, director,
            CreateAccount(hasher, "e1", "Е1 · Исполнитель", UserRole.Employee, password, development.Id, manager1.Id),
            CreateAccount(hasher, "e2", "Е2 · Исполнитель", UserRole.Employee, password, development.Id, manager1.Id),
            CreateAccount(hasher, "e3", "Е3 · Исполнитель", UserRole.Employee, password, operations.Id, manager2.Id));

        var scaleId = Guid.NewGuid();
        db.Add(new ScaleVersion
        {
            Id = scaleId, Name = "S1", AuthorId = director.Id,
            EffectiveAt = new DateTimeOffset(2020, 1, 1, 0, 0, 0, TimeSpan.Zero),
            Options = [
                new ScaleOption { Id = Guid.NewGuid(), ScaleId = scaleId, Novelty = "Типовая", Qualification = "Базовая", Coefficient = 1m },
                new ScaleOption { Id = Guid.NewGuid(), ScaleId = scaleId, Novelty = "Новая", Qualification = "Повышенная", Coefficient = 1.5m }
            ]
        });
        await db.SaveChangesAsync();
    }

    private static Account CreateAccount(IPasswordHasher<Account> hasher, string login, string name, UserRole role,
        string password, Guid? departmentId = null, Guid? managerId = null)
    {
        var account = new Account
        {
            Id = Guid.NewGuid(), Login = login, DisplayName = name, Role = role, Status = AccountStatus.Active,
            DepartmentId = departmentId, ManagerId = managerId
        };
        account.PasswordHash = hasher.HashPassword(account, password);
        return account;
    }
}
