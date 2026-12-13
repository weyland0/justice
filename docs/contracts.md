# HTTP API Justice v1

Актуальный префикс — `/api/v1`. Контракты заданы в `src/Justice.Contracts/V1.cs`; маршруты — `src/Justice.Web/Api/V1Api.cs`. Старый `/api` удалён. Внутренние интерфейсы `IAccounts`, `IWorkflow`, `IManagement` служат проекциями для Razor Pages и не заменяют HTTP-контракт.

JSON UTF-8, camelCase. UUID — строки; даты — `YYYY-MM-DD`; моменты — UTC ISO 8601 с `Z` и миллисекундами; decimal — строки с точкой. Роли: `EXECUTOR`, `MANAGER`, `ADMIN`, `HEAD`. Статусы задач: `ASSIGNED`, `WORKING`, `REVIEW`, `REWORK`, `ACCEPTED`; доступа: `PENDING`, `ACTIVE`, `REJECTED`, `BLOCKED`.

Вход принимает `login`, `password`, `client=DESKTOP` или `WEB`. Ответ Session содержит `user`, `expiresAt`, `requirePasswordChange`, для DESKTOP — `desktopToken`. `/me` возвращает плоский профиль пользователя с теми же данными текущего сеанса. Срок — восемь часов от входа, без скользящего продления. Bearer и cookie проверяются по серверному сеансу. Веб-cookie Secure/HttpOnly/SameSite=Lax; изменяющие запросы требуют анти-CSRF-токен Razor-формы или заголовок `X-CSRF-TOKEN`.

Все изменения, кроме регистрации, входа, смены пароля и выхода, требуют UUID `Idempotency-Key`. Пользователь, операция и ключ определяют сохранённый результат. Порядок свойств JSON канонизируется. Тот же вход возвращает исходные HTTP-код и тело; другое содержимое — `409 IDEMPOTENCY_CONFLICT`. До повтора заново проверяются права и область. Изменение, аудит и квитанция фиксируются одной транзакцией. Razor-формы используют тот же механизм с сохранённым ключом логического действия.

Списковые GET поддерживают `page>=1`, `pageSize=1..100` (50 по умолчанию), ответ `{items,page,pageSize,total}`. Карточки и статистика возвращают полную вложенную выборку. Фильтр задач относится к созданию; статистика — к приёмке. Создание возвращает 201, чтение/изменение — 200.

| Операции | Доступ |
|---|---|
| POST `/auth/register`, `/auth/login` | Регистрация/вход |
| GET `/me`, POST `/auth/password`, `/auth/logout` | Текущий сеанс; повторный выход безопасен |
| GET/POST `/tasks`, GET `/tasks/{id}` | Свой исполнитель / текущий менеджер; назначение — менеджер |
| POST `/tasks/{id}/start`, `/stop`, `/reports` | Исполнитель своей задачи; версия и ID интервала при остановке |
| POST `/reports/{id}/review` | Текущий менеджер; ACCEPT/RETURN |
| PUT `/intervals/{id}`, POST `/intervals/{id}/close` | Исправление закрытого / исключительное закрытие открытого |
| GET `/statistics` | startDate, endDate; employeeIds менеджера либо departmentId руководителя |
| GET/POST `/payments`, GET/PUT `/payments/{id}` | Разрешённая область; запись — менеджер; revision выбирает историю |
| GET/POST `/users`, PUT `/users/{id}/access` | Администратор |
| GET `/departments` | Администратор / разрешённые подразделения руководителя |
| GET/POST `/scales`, PUT `/scales/{id}`, POST `/scales/{id}/approve` | Руководитель; менеджеру доступны утверждённые версии |
| GET `/audit` | Изменения доступа администратора, рабочие объекты менеджера, шкалы/оплата руководителя |

Ошибка: `{code,message,field?,currentVersion?}`. 400 — неверный ввод; 401 — сеанс; 403 — роль или явно запрещённая выборка; 404 — чужая/отсутствующая точечная запись; 409 — состояние/версия/период/снимок/ключ. Точные коды: `LOGIN_TAKEN`, `VERSION_CONFLICT`, `IDEMPOTENCY_CONFLICT`, `STATS_CHANGED`.

Оплата проверяет показанную `statisticsRevision`. При изменении принятой выборки суммы требуют повторного подтверждения. Исторические редакции и их снимки не переписываются.
