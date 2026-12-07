\set ON_ERROR_STOP on

BEGIN;

DO $$
BEGIN
    IF current_database() <> 'justice_load' THEN
        RAISE EXCEPTION 'This fixture requires the separate justice_load database.';
    END IF;
    IF EXISTS (SELECT 1 FROM "WorkTasks") OR EXISTS (
        SELECT 1 FROM "Accounts" WHERE "Login" LIKE 'load-__'
    ) THEN
        RAISE EXCEPTION 'Migrate a fresh justice_load database before seeding.';
    END IF;
    IF NOT EXISTS (
        SELECT 1 FROM "Accounts" WHERE "Login" = 'e1' AND "Role" = 0 AND "Status" = 1
            AND "ManagerId" IS NOT NULL AND "PasswordHash" <> ''
    ) THEN
        RAISE EXCEPTION 'The active demo e1, manager, and a known demo password are required.';
    END IF;
    IF NOT EXISTS (
        SELECT 1 FROM "ScaleVersions" s JOIN "ScaleOptions" o ON o."ScaleId" = s."Id"
        WHERE s."Name" = 'S1' AND o."Coefficient" = 1.5
    ) THEN
        RAISE EXCEPTION 'The demo scale S1 with coefficient 1.5 is required.';
    END IF;
END;
$$;

INSERT INTO "Accounts" ("Id", "Login", "DisplayName", "PasswordHash", "Role", "Status",
    "ManagerId", "DepartmentId", "SessionVersion")
SELECT md5('justice-t13-employee:' || n)::uuid, 'load-' || lpad(n::text, 2, '0'),
    'Т-13 · Исполнитель ' || n, demo."PasswordHash", demo."Role", demo."Status",
    demo."ManagerId", demo."DepartmentId", 0
FROM generate_series(1, 50) n
CROSS JOIN (SELECT * FROM "Accounts" WHERE "Login" = 'e1') demo;

CREATE TEMP TABLE load_fixture ON COMMIT DROP AS
SELECT employee_number, task_number,
    md5('justice-t13-employee:' || employee_number)::uuid AS employee,
    md5('justice-t13-task:' || employee_number || ':' || task_number)::uuid AS task,
    md5('justice-t13-interval:' || employee_number || ':' || task_number)::uuid AS interval_id,
    md5('justice-t13-report:' || employee_number || ':' || task_number)::uuid AS report,
    TIMESTAMPTZ '2026-11-02 07:00:00+00' + task_number * INTERVAL '2 hours' AS actual_start
FROM generate_series(1, 50) employee_number
CROSS JOIN generate_series(1, 200) task_number;

INSERT INTO "WorkTasks" ("Id", "EmployeeId", "ManagerId", "Title", "Description",
    "ExpectedResult", "ScaleVersionId", "ScaleOptionId", "Coefficient", "Status",
    "TimerState", "Version", "CreatedAt", "AcceptedReportId", "AcceptedAt",
    "ActualHours", "WeightedHours")
SELECT f.task, f.employee, employee."ManagerId", 'Т-13 · Задача ' || f.task_number,
    'Синтетическое задание для нагрузочного теста Justice.',
    'Сохранён результат выполнения контрольного задания.',
    scale."ScaleId", scale."Id", scale."Coefficient",
    CASE WHEN f.task_number <= 8 THEN 0 WHEN f.task_number <= 56 THEN 1 ELSE 4 END,
    CASE WHEN f.task_number <= 8 THEN 0 ELSE 3 END,
    CASE WHEN f.task_number <= 8 THEN 1 WHEN f.task_number <= 56 THEN 3 ELSE 5 END,
    f.actual_start - INTERVAL '1 day',
    CASE WHEN f.task_number >= 57 THEN f.report END,
    CASE WHEN f.task_number >= 57 THEN f.actual_start + INTERVAL '75 minutes' END,
    CASE WHEN f.task_number >= 57 THEN 1 END,
    CASE WHEN f.task_number >= 57 THEN scale."Coefficient" END
FROM load_fixture f
JOIN "Accounts" employee ON employee."Id" = f.employee
CROSS JOIN (
    SELECT o.* FROM "ScaleOptions" o JOIN "ScaleVersions" s ON s."Id" = o."ScaleId"
    WHERE s."Name" = 'S1' AND o."Coefficient" = 1.5 ORDER BY o."Id" LIMIT 1
) scale;

INSERT INTO "WorkIntervals" ("Id", "TaskId", "EmployeeId", "Start", "End", "Version")
SELECT interval_id, task, employee, actual_start, actual_start + INTERVAL '1 hour', 2
FROM load_fixture WHERE task_number >= 9;

INSERT INTO "WorkReports" ("Id", "TaskId", "Revision", "SubmittedBy", "Text", "SubmittedAt",
    "Decision", "ReviewedBy", "ReviewerName", "ReviewedAt")
SELECT f.report, f.task, 1, f.employee, 'Контрольный результат принят.',
    f.actual_start + INTERVAL '65 minutes', 1, manager."Id", manager."DisplayName",
    f.actual_start + INTERVAL '75 minutes'
FROM load_fixture f
JOIN "Accounts" employee ON employee."Id" = f.employee
JOIN "Accounts" manager ON manager."Id" = employee."ManagerId"
WHERE f.task_number >= 57;

COMMIT;

ANALYZE "Accounts";
ANALYZE "WorkTasks";
ANALYZE "WorkIntervals";
ANALYZE "WorkReports";

SELECT count(*) AS tasks FROM "WorkTasks";
SELECT count(*) AS load_employees FROM "Accounts" WHERE "Login" LIKE 'load-__';
SELECT "Status", count(*) AS tasks FROM "WorkTasks" GROUP BY "Status" ORDER BY "Status";
