# Контракты Justice

Razor Pages используют IAccounts, IWorkflow и IManagement из Justice.Contracts. Веб-вход — cookie со схемой `web`, ClaimTypes.NameIdentifier содержит ID пользователя, ClaimTypes.Role — значение UserRole. Страница входа — `/Login`. Бэкенд перепроверяет актуальный статус и область прав по данным PostgreSQL.

WPF использует HTTPS, JSON camelCase, перечисления строками с точным именем члена C#, ID в формате UUID. После входа передаёт `Authorization: Bearer <accessToken>`. Серверные даты в UTC, отчётные даты в часовом поясе компании. Начало периода включается, конец исключается.

| Метод | Путь | Вход | Результат |
| --- | --- | --- | --- |
| POST | /api/auth/register | RegistrationRequest | 204 |
| POST | /api/auth/login | LoginRequest | SessionDto |
| POST | /api/auth/logout | — | 204 |
| GET | /api/auth/me | — | UserDto |
| GET | /api/tasks | status (необязательно) | WorkTaskDto[] |
| GET | /api/tasks/{id} | — | WorkTaskDto |
| POST | /api/tasks/{id}/timer | TimerCommandRequest | WorkTaskDto |
| POST | /api/tasks/{id}/reports | SubmitReportRequest | WorkTaskDto |
| GET | /api/statistics | from, to (YYYY-MM-DD) | StatisticsDto |
| GET | /api/payments | from, to (YYYY-MM-DD) | PaymentDto[] |

Штатные ошибки имеют JSON-поля `code`, `message`, `field` (необязательное). 400 означает ошибку ввода, 401 — недействующий сеанс, 403 — отсутствие полномочий, 404 — отсутствующую или недоступную запись, 409 — конфликт состояния или версии.

Таймер содержит подтверждённое состояние, текущее серверное время, начало открытого интервала и сумму закрытых интервалов в секундах. Сетевой повтор команды использует исходный requestId и исходные поля. При конфликте версии клиент перечитывает карточку. DTO определены в Justice.Contracts.

Первый общий прогон Т-03 использует синтетических М1, Е1 и Е3 и шкалу S1. М1 закреплён за Е1 по тестовым данным, а Е3 закреплён за другим менеджером. М1 назначает Е1 задачу с коэффициентом 1,5, Е1 видит статус Assigned и коэффициент через HTTPS API и WPF.
