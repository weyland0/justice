# Justice

Учебный МВП учёта задач, проверенных трудозатрат и решений об оплате. Исполнитель работает в WPF для Windows; менеджер, администратор и руководитель — в Razor Pages. Общий сервер ASP.NET Core применяет правила и хранит данные в PostgreSQL. Концепция и структура проекта сохранены; реализация ориентирована на доработанную функциональную спецификацию и группы Т-01–Т-15.

## Как разобраться в коде

Начните с [путеводителя по архитектуре](docs/architecture.md): в нём есть дерево папок, роли классов, полный путь кнопки таймера и таблица «требование ФС → код».

## Быстрый демонстрационный запуск

Нужны .NET 10 SDK, PostgreSQL и Windows для запуска WPF. Для сервера и тестов подходит также другая платформа .NET 10. Создайте **отдельную пустую демонстрационную** базу `justice_demo` и настройте PostgreSQL-роль.

```powershell
dotnet restore
dotnet dev-certs https --trust
$env:ConnectionStrings__Justice = 'Host=localhost;Database=justice_demo;Username=justice;Password=<пароль БД>'
$env:ASPNETCORE_ENVIRONMENT = 'Development'
$env:Demo__Password = '<синтетический пароль, 12–128 символов>'
dotnet run --project src/Justice.Web -- --initialize
dotnet run --project src/Justice.Web
```

Сервер по умолчанию: `https://localhost:7146`. В демонстрационной базе создаются `admin1`, `manager1`, `manager2`, `head1`, `executor1`–`executor3` с указанным синтетическим паролем и учебной шкалой ДЕМО-1. Это готовые **тестовые данные**; они не используются при чистой рабочей установке и не подтверждают согласование шкалы преподавателем.

```powershell
dotnet run --project src/Justice.Desktop
```

В рабочей установке создаётся только первый `admin`; остальные пользователи, область руководителя и шкала создаются через интерфейсы. См. [установку и восстановление](docs/operations.md) и [руководство четырёх ролей](docs/user-guide.md).

## Проверки

Укажите отдельную синтетическую базу с правом создания/удаления тестовых схем. Тесты не используют демонстрационную или рабочую базу.

```powershell
$env:JUSTICE_TEST_CONNECTION = 'Host=localhost;Database=justice_tests;Username=justice;Password=<пароль>'
dotnet test Justice.sln -c Release
```

Без этой переменной интеграционные тесты отмечаются как неприменённые; это не успешный прогон. Чистые модульные проверки можно запускать независимо:

```powershell
dotnet test tests/Justice.Tests --filter FullyQualifiedName~PureRulesTests
```

Настоящий HTTPS/API smoke запускается на свежей отдельной демонстрационной базе:

```powershell
$env:JUSTICE_DEMO_PASSWORD = '<тот же синтетический пароль>'
python tools/spec-smoke.py --url https://localhost:7146 --ca-file localhost.pem --output smoke.json
```

Сертификат должен быть доверен тестовым клиентом; проверки TLS не отключаются в приложениях. [Т-13](tools/load-test/README.md) имеет отдельную базу и профиль 40/5/5. [Статус проверок](docs/verification.md) отличает автоматические проверки от полной учебной приёмки.

## Устройство и поставка

- [Архитектура и соответствие требованиям](docs/implementation-map.md)
- [HTTP API v1](docs/contracts.md)
- [Формулы и точность](docs/calculations.md)
- [Установка, копии, обновление и откат](docs/operations.md)

```powershell
python tools/publish.py
```

Получаются архивы сервера, Windows x64 с `Install.ps1`/`Uninstall.ps1` и исходников. В манифесте поставки указаны commit, миграции и SHA-256 файлов. Сборка не означает прохождения установки WPF на чистой Windows.
