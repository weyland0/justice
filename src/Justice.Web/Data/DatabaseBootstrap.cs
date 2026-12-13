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
        {
            return;
        }

        if (development && configuration["Demo:Password"] is { Length: >= 12 and <= 128 } demoPassword)
        {
            await CreateDemoAsync(db, hasher, demoPassword);
            return;
        }

        var password = configuration["Bootstrap:AdminPassword"];
        if (password is not { Length: >= 12 and <= 128 })
        {
            throw new InvalidOperationException("Для первой установки задайте Bootstrap__AdminPassword (12–128 символов).");
        }

        var departments = configuration.GetSection("Bootstrap:Departments").Get<string[]>() ?? ["Основное подразделение"];
        db.Departments.AddRange(departments.Select(name => name.Trim()).Where(name => name.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(name => new Department
            {
                Id = Guid.NewGuid(),
                Name = name
            }));
        var firstAdmin = CreateAccount(hasher, "admin", "Администратор Justice", UserRole.Administrator, password);
        firstAdmin.RequirePasswordChange = true;
        db.Accounts.Add(firstAdmin);
        await db.SaveChangesAsync();
    }

    private static async Task CreateDemoAsync(JusticeDb db, IPasswordHasher<Account> hasher, string password)
    {
        var development = new Department
        {
            Id = Guid.NewGuid(),
            Name = "Разработка"
        };
        var operations = new Department
        {
            Id = Guid.NewGuid(),
            Name = "Поддержка"
        };
        db.Departments.AddRange(development, operations);
        var admin = CreateAccount(hasher, "admin1", "А1 · Администратор", UserRole.Administrator, password);
        var manager1 = CreateAccount(hasher, "manager1", "М1 · Менеджер", UserRole.Manager, password, development.Id);
        var manager2 = CreateAccount(hasher, "manager2", "М2 · Менеджер", UserRole.Manager, password, operations.Id);
        var director = CreateAccount(hasher, "head1", "Р1 · Руководитель", UserRole.Director, password, development.Id);
        db.Accounts.AddRange(
            admin,
            manager1,
            manager2,
            director,
            CreateAccount(hasher, "executor1", "Е1 · Исполнитель", UserRole.Employee, password, development.Id, manager1.Id),
            CreateAccount(hasher, "executor2", "Е2 · Исполнитель", UserRole.Employee, password, development.Id, manager1.Id),
            CreateAccount(hasher, "executor3", "Е3 · Исполнитель", UserRole.Employee, password, operations.Id, manager2.Id));
        var scaleId = Guid.NewGuid();
        db.DepartmentAccess.Add(new DepartmentAccess
        {
            DirectorId = director.Id,
            DepartmentId = development.Id
        });
        // Demo data is opt-in and synthetic. A clean installation creates the scale through the head's UI.
        db.Add(new ScaleVersion
        {
            Id = scaleId,
            Name = "ДЕМО-1",
            AuthorId = director.Id,
            ApprovedBy = director.Id,
            ApprovedAt = DateTimeOffset.UtcNow,
            EffectiveAt = DateTimeOffset.UtcNow,
            AttributeDefinitionsJson = System.Text.Json.JsonSerializer.Serialize(Justice.Web.Application.Scales.DemoScaleDefinition.Attributes),
            Options = Justice.Web.Application.Scales.DemoScaleDefinition.Rules
                .Select(rule => new ScaleOption
                {
                    Id = Guid.NewGuid(),
                    ScaleId = scaleId,
                    Novelty = rule.Attributes["NOVELTY"],
                    Qualification = rule.Attributes["QUALIFICATION"],
                    Coefficient = rule.Coefficient,
                    AttributesJson = System.Text.Json.JsonSerializer.Serialize(rule.Attributes)
                }).ToList()
        });
        await db.SaveChangesAsync();
    }

    private static Account CreateAccount(
        IPasswordHasher<Account> hasher,
        string login,
        string name,
        UserRole role,
        string password,
        Guid? departmentId = null,
        Guid? managerId = null)
    {
        var account = new Account
        {
            Id = Guid.NewGuid(),
            Login = login,
            DisplayName = name,
            Role = role,
            Status = AccountStatus.Active,
            DepartmentId = departmentId,
            ManagerId = managerId
        };
        account.PasswordHash = hasher.HashPassword(account, password);
        return account;
    }
}
