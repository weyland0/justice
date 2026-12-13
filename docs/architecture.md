# Как устроен код Justice

Этот файл — точка входа для чтения кода и подготовки к защите. Архитектура приложения сохраняет три проекта: общий контракт, сервер с веб-страницами и Windows-клиент. Функциональная спецификация задаёт поведение; папки и классы ниже показывают, где оно реализовано.

## 1. Сначала откройте эти файлы

1. `src/Justice.Web/Program.cs` — запуск сервера. Здесь видны регистрация частей приложения и подключение обработки запросов.
2. `src/Justice.Web/Bootstrap/ApplicationRegistration.cs` — из каких сервисов состоит приложение и какие интерфейсы они реализуют.
3. `src/Justice.Web/Api/V1Api.cs` — какие разделы HTTP API подключены.
4. `src/Justice.Web/Application/Tasks/TaskWorkflowService.cs` — общий вход в сценарии задач, используемый API и веб-страницами.
5. `src/Justice.Web/Application/Tasks/TaskTimerService.cs` — конкретный пример рабочего сценария.

Миграции и автоматически созданные `bin`/`obj` не нужны для первого знакомства. Миграции описывают историю схемы базы; `bin`/`obj` появляются при сборке.

## 2. Три проекта

| Проект | Назначение | Что здесь искать |
|---|---|---|
| `Justice.Contracts` | Общие типы данных и интерфейсы | Поля задачи/отчёта/платежа, запросы, ответы, перечисления и операции сервисов |
| `Justice.Web` | Сервер и веб-интерфейс управленческих ролей | Проверки доступа, правила, сценарии, HTTP API, Razor Pages и сохранение в PostgreSQL |
| `Justice.Desktop` | WPF-приложение исполнителя | Окно, команды кнопок, запросы к серверу и отображение ответов |

`Justice.Contracts` — библиотека, её отдельно не запускают. WPF не подключается к PostgreSQL: он обращается к серверу через HTTPS. Веб-страницы выполняются на сервере и вызывают те же прикладные сервисы напрямую.

## 3. Папки сервера

```text
Justice.Web/
├── Program.cs                 Запуск приложения
├── Bootstrap/                 Сборка зависимостей и конвейера HTTP
├── Api/                       HTTP-граница: принять запрос, вызвать сценарий, вернуть ответ
│   ├── Authentication/        Регистрация, вход, профиль, пароль, выход
│   ├── Users/                 Пользователи, роли и подразделения
│   ├── Tasks/                 Назначение, список, карточка, команды таймера
│   ├── Reports/               Отправка и проверка отчётов
│   ├── Intervals/             Коррекция и исключительное закрытие интервала
│   ├── Scales/                Проекты шкал и утверждение
│   ├── Statistics/            Сводки
│   ├── Payments/              Решения об оплате
│   ├── Audit/                 История действий
│   ├── Queries/               Чтение и проекции данных для API
│   ├── Serialization/         Преобразование моделей и формат JSON
│   └── Common/                Параметры запроса и общая HTTP-валидация
├── Pages/                     Razor-страницы, формы и их обработчики
├── Application/               Прикладные сценарии системы
│   ├── Accounts/              Учётные записи и доступ
│   ├── Tasks/                 Назначение, таймер, отчёты, коррекции
│   ├── Scales/                Работа со шкалами сложности
│   ├── Statistics/            Выборка принятых задач и точные итоги
│   ├── Payments/              Сохранение решений и редакций оплаты
│   ├── Common/                Транзакции, повтор запросов, аудит, проверка полей
│   └── Abstractions/          Интерфейсы доступа и выбора коэффициента
├── Workflow/                  Модель задачи и правила её состояний
│   └── Models/                Задача, интервал и версия отчёта
├── Data/                      Хранение в PostgreSQL через EF Core
│   ├── Entities/              Учётные записи, шкалы, платежи и служебные записи
│   ├── Configurations/        Таблицы, связи, ограничения и точность полей
│   ├── Queries/               Запросы/блокировки задач
│   └── Migrations/            История изменений схемы
└── Infrastructure/            Серверные сеансы и часовой пояс компании
```

Это модульный монолит: один сервер разделён по обязанностям. Дополнительных сетевых сервисов нет. `Application` использует `JusticeDb` и EF Core; отдельный универсальный слой репозиториев здесь не введён. Доступ к данным виден непосредственно в сценариях и специализированных запросах.

## 4. Как проходит действие

```mermaid
flowchart TD
    A[Кнопка WPF] --> B[Команда MainViewModel]
    B --> C[TaskApi и JusticeHttpClient]
    C --> D[Обработчик HTTP API]
    E[Веб-форма] --> F[Обработчик Razor Page]
    D --> G[MutationExecutor: права, транзакция, повтор запроса]
    F --> G
    G --> H[Сервис конкретного сценария]
    H --> I[Правила состояния задачи]
    H --> J[JusticeDb / EF Core]
    J --> K[(PostgreSQL)]
```

HTTP-обработчик знает адрес и формат запроса. Сервис знает последовательность рабочего действия. Правила определяют допустимость перехода. EF Core переводит операции с объектами в SQL. Кнопка не принимает окончательное решение о допустимости операции: сервер проверяет его независимо от интерфейса.

## 5. Пример: исполнитель нажал «Начать работу»

| Шаг | Файл | Что происходит |
|---|---|---|
| 1 | `Justice.Desktop/MainWindow.xaml` | Кнопка связана с `StartCommand` |
| 2 | `Justice.Desktop/ViewModels/MainWindow/MainViewModel.Timer.cs` | Создаётся `TimerCommandRequest` с версией задачи и UUID запроса |
| 3 | `Justice.Desktop/Services/Tasks/TaskApi.cs` | `ChangeTimerAsync` выбирает маршрут `/api/v1/tasks/{id}/start` |
| 4 | `Justice.Desktop/Services/Http/JusticeHttpClient.cs` | Отправляется HTTPS-запрос с токеном и Idempotency-Key |
| 5 | `Justice.Web/Api/Tasks/TasksEndpoints.cs` | `StartAsync` переводит HTTP-ввод в команду приложения |
| 6 | `Justice.Web/Application/Common/MutationExecutor.cs` | Проверяются права и повтор ключа; открывается общая транзакция |
| 7 | `Justice.Web/Application/Tasks/TaskWorkflowService.cs` | Вызов передаётся сервису таймера |
| 8 | `Justice.Web/Application/Tasks/TaskTimerService.cs` | Проверяются версия, состояние и отсутствие другого открытого интервала; создаётся `WorkInterval` |
| 9 | `Justice.Web/Workflow/WorkTaskStates.cs` и `WorkflowRules.cs` | Определяется допустимость начала работы в текущем состоянии |
| 10 | `Justice.Web/Application/Tasks/TaskMutationExecutor.cs` | Общая часть изменения задачи: блокировка сотрудника, аудит, новая версия и сохранение результата |
| 11 | `Justice.Web/Data/JusticeDb.cs` | Изменения передаются PostgreSQL через EF Core |

Шаги 8–10 вложены: `TaskTimerService` передаёт своё изменение в `TaskMutationExecutor`, который выполняет его между блокировкой и сохранением. Внешний `MutationExecutor` сохраняет HTTP-ответ, внутренний — результат сценария задачи. Это два уровня повторяемости с разными ключами операций; они участвуют в одной транзакции через `DataUnit`.

При остановке заполняется окончание интервала. Рабочее время определяется по сохранённым интервалам, поэтому закрытие окна не завершает работу автоматически.

## 6. Где реализованы требования

Все пути в этой таблице начинаются с `src/Justice.Web/`, кроме явно указанных файлов клиента.

| Требование | Сценарий / правило | Интерфейс |
|---|---|---|
| ПТ-1: регистрация и вход | `Application/Accounts/AccountsService.cs`: `RegisterAsync`, `SignInAsync`; сеансы — `Infrastructure/Authentication` | `Api/Authentication`; `Pages/Login`; WPF AuthenticationApi |
| ПТ-2: назначение и сложность | `Application/Tasks/TaskAssignmentService.cs`: `AssignAsync`; `Application/Scales/ScaleService.cs`: выбор действующей версии | `Api/Tasks`; `Pages/Manager/Tasks` |
| ПТ-3: учёт времени | `Application/Tasks/TaskTimerService.cs`: `TimerAsync`; `Workflow/WorkflowRules.cs` | `Api/Tasks`; WPF MainViewModel.Timer |
| ПТ-4: отчёт и проверка | `Application/Tasks/TaskReportService.cs`: `SubmitAsync`, `ReviewAsync`; `Workflow/WorkTaskStates.cs` | `Api/Reports`; `Pages/Manager/TaskDetails`; WPF MainViewModel.Reports |
| ПТ-5: проверенные трудозатраты | `Application/Tasks/TaskIntervalService.cs`: `CorrectAsync`; расчёт при приёмке — `Workflow/WorkTaskStates.cs` | `Api/Intervals`; `Pages/Manager/TaskDetails` |
| ПТ-6: статистика | `Application/Statistics/StatisticsService.cs`: `ReadForEmployeesAsync`; область — `StatisticsScope.cs` | `Api/Statistics`; `Pages/Manager/Statistics`; `Pages/Director/Summary` |
| ПТ-7: зарплата и премия | `Application/Payments/PaymentService.cs`: `SavePaymentAsync`; история — `PaymentRevision` | `Api/Payments`; `Pages/Manager/Statistics` |
| ПТ-8: личные данные исполнителя | Проверенные сервером задачи, статистика и история оплаты | `Justice.Desktop/ViewModels/MainWindow`; `Justice.Desktop/Services` |
| ПТ-9: управление доступом | `Application/Accounts/AccountsService.cs`: `CreateAsync`, `UpdateAsync`; серверный отзыв сеансов | `Api/Users`; `Pages/Admin/Accounts` |
| ПТ-10: руководитель и шкалы | `Application/Scales/ScaleService.cs`: `SaveDefinitionAsync`, `PublishScaleAsync`; полнота — `ScaleDefinitionValidator.cs` | `Api/Scales`; `Pages/Director/Scales`, `Summary` |
| ПТ-11: два вида клиента | WPF для исполнителя и серверные Razor Pages управленческих ролей | `Justice.Desktop/MainWindow.xaml`; `Justice.Web/Pages` |

Системные требования распределены между компонентами: HTTPS и сеансы — `Bootstrap`/`Infrastructure`; транзакции и повторы — `Application/Common` и `Data/DataUnit.cs`; точность — правила/конфигурации/JSON-преобразователи; копии и восстановление — `tools/operations.py`, `tools/restore-check.py`. Нагрузочные и эксплуатационные требования подтверждаются протоколами на конкретной сборке, а не только наличием классов.

## 7. Где считается время и оплата

При приёмке отчёта в `Workflow/WorkTaskStates.cs` фиксируются фактические миллисекунды и взвешенные миллисекунды:

```text
Фактическое время = сумма длительностей закрытых интервалов
Взвешенное время = фактическое время × зафиксированный коэффициент задачи
```

`StatisticsService` суммирует точные значения принятых задач. Перевод в часы и округление выполняются после суммирования. `PaymentService` сохраняет введённые менеджером зарплату и премию вместе со снимком статистики. Автоматической формулы «зарплата = часы × ставка» в системе нет: решение принимает менеджер.

## 8. Как устроен Windows-клиент

`MainWindow.xaml` задаёт внешний вид. `MainViewModel` предоставляет данные и команды для этого окна. Его части находятся в `ViewModels/MainWindow`:

- `MainViewModel.cs` — общие поля, создание команд и уведомления интерфейса;
- `.Authentication.cs` — вход, регистрация и пароль;
- `.Tasks.cs` — список и карточка задачи;
- `.Timer.cs` — команды учёта времени;
- `.Reports.cs` — ввод и отправка отчёта;
- `.Statistics.cs` — личная статистика и оплата;
- `.Requests.cs` — выполнение и повтор незавершённого запроса, обработка ошибок.

`partial` означает части одного класса. Один DataContext и существующие XAML-привязки сохранены; это не семь независимых моделей окон. Файлы разделены по сценариям, чтобы команды нужного раздела находились рядом.

В `Services` разделены настоящие обязанности: `JusticeHttpClient` отправляет запросы; `SessionTokenStore` защищает токен средствами Windows; `AuthenticationApi`, `TaskApi`, `StatisticsApi` задают запросы разделов; `ApiResponseMapping` переводит HTTP-ответы в модели отображения. `JusticeApi` объединяет эти части за интерфейсом `IJusticeApi`.

## 9. Как читать C# в этом проекте

| Запись | Значение |
|---|---|
| `class` | Класс, который хранит состояние или выполняет операции |
| `record` / `Dto` | Описание передаваемых данных; обычно без рабочего сценария внутри |
| `interface` / имя с `I` | Набор операций, которые должен предоставлять компонент |
| `Task<T>` и `async/await` | Операция может ждать БД/сеть и затем вернуть значение типа T |
| `Guid actor` | Идентификатор пользователя, выполняющего действие |
| `CancellationToken` | Возможность прекратить ожидание запроса |
| `Version` | Номер состояния записи для обнаружения устаревшего изменения |
| `Idempotency-Key` / `RequestId` | Идентификатор команды: её повтор не создаёт вторую запись |
| `DbContext` / `JusticeDb` | Доступ к данным через Entity Framework Core |
| `AsNoTracking()` | Чтение объектов, изменения которых не нужно автоматически сохранять |

Короткое объявление поля или record нормально: оно описывает данные. Рабочие методы теперь имеют обычные блоки, а группы запросов и сценарии вынесены в отдельные классы. Новое поведение добавляется в соответствующий раздел, а не в общий файл всех операций.

## 10. Проверки и границы рефакторинга

Поведение по ФС, HTTP-маршруты, поля JSON и схема PostgreSQL должны сохраняться. Учебные DOCX не редактировались. История миграций сохранена. Набор регрессионных проверок находится в `tests/Justice.Tests`; результаты именно этого рефакторинга — в [refactoring-verification.md](refactoring-verification.md).

Для следующего изменения сначала найдите строку требования в таблице выше, затем пройдите путь от интерфейса к сервису и правилам. Для примера таймера все нужные шаги уже перечислены в разделе 5.
