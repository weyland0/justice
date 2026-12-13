\set ON_ERROR_STOP on
BEGIN;
DO $$ BEGIN
 IF current_database()<>'justice_load' THEN RAISE EXCEPTION 'Only the dedicated justice_load database is allowed'; END IF;
 IF EXISTS(SELECT 1 FROM "WorkTasks") THEN RAISE EXCEPTION 'Start with a fresh load database'; END IF;
 IF NOT EXISTS(SELECT 1 FROM "Accounts" WHERE "Login"='executor1') THEN RAISE EXCEPTION 'Initialize synthetic demo accounts first'; END IF;
END $$;
INSERT INTO "Departments"("Id","Name") SELECT ('10000000-0000-0000-0000-'||lpad(n::text,12,'0'))::uuid,'Нагрузочный отдел '||n FROM generate_series(1,5)n;
INSERT INTO "Accounts"("Id","Login","DisplayName","PasswordHash","Role","RolesMask","Status","DepartmentId","ManagerId","SessionVersion","Version","RequirePasswordChange")
SELECT ('20000000-0000-0000-0000-'||lpad(n::text,12,'0'))::uuid,'load-'||lpad(n::text,2,'0'),'Нагрузочный пользователь '||n,
(SELECT "PasswordHash" FROM "Accounts" WHERE "Login"='executor1'),CASE WHEN n<=40 THEN 0 WHEN n<=45 THEN 1 ELSE 3 END,CASE WHEN n<=40 THEN 1 WHEN n<=45 THEN 2 ELSE 8 END,1,
('10000000-0000-0000-0000-'||lpad((CASE WHEN n<=40 THEN (n-1)/8+1 WHEN n<=45 THEN n-40 ELSE n-45 END)::text,12,'0'))::uuid,
CASE WHEN n<=40 THEN ('20000000-0000-0000-0000-'||lpad(((n-1)/8+41)::text,12,'0'))::uuid END,0,1,false
FROM generate_series(1,50)n;
INSERT INTO "DirectorDepartments"("DirectorId","DepartmentId") SELECT "Id","DepartmentId" FROM "Accounts" WHERE "Login" IN ('load-46','load-47','load-48','load-49','load-50');
INSERT INTO "WorkTasks"("Id","EmployeeId","ManagerId","Title","Description","ExpectedResult","ScaleVersionId","ScaleOptionId","Coefficient","Status","TimerState","Version","CreatedAt","AcceptedAt","AcceptedReportId","ActualHours","WeightedHours","ActualMilliseconds","WeightedMilliseconds","AttributesJson")
SELECT ('30000000-0000-0000-0000-'||lpad(((n-1)*250+t)::text,12,'0'))::uuid,
('20000000-0000-0000-0000-'||lpad(n::text,12,'0'))::uuid,
('20000000-0000-0000-0000-'||lpad(((n-1)/8+41)::text,12,'0'))::uuid,'Нагрузочная задача '||n||'/'||t,'Синтетические данные','Контрольный результат',o."ScaleId",o."Id",1,
CASE WHEN t<=200 THEN 0 ELSE 4 END,CASE WHEN t<=200 THEN 0 ELSE 3 END,1,'2026-11-01T00:00:00Z',
CASE WHEN t>200 THEN '2026-11-15T12:00:00Z'::timestamptz END,
CASE WHEN t>200 THEN ('40000000-0000-0000-0000-'||lpad(((n-1)*250+t)::text,12,'0'))::uuid END,
CASE WHEN t>200 THEN 1 END,CASE WHEN t>200 THEN 1 END,CASE WHEN t>200 THEN 3600000 END,CASE WHEN t>200 THEN 3600000 END,o."AttributesJson"
FROM generate_series(1,40)n CROSS JOIN generate_series(1,250)t
CROSS JOIN LATERAL(SELECT o.* FROM "ScaleOptions" o JOIN "ScaleVersions" s ON s."Id"=o."ScaleId" WHERE o."Coefficient"=1 AND s."EffectiveAt"<=CURRENT_TIMESTAMP ORDER BY s."EffectiveAt" DESC LIMIT 1)o;
INSERT INTO "WorkIntervals"("Id","TaskId","EmployeeId","Start","End","Version")
SELECT ('50000000-0000-0000-0000-'||lpad(((n-1)*250+t)::text,12,'0'))::uuid,
('30000000-0000-0000-0000-'||lpad(((n-1)*250+t)::text,12,'0'))::uuid,
('20000000-0000-0000-0000-'||lpad(n::text,12,'0'))::uuid,
'2026-11-01T00:00:00Z'::timestamptz+(t-201)*INTERVAL '1 hour','2026-11-01T00:00:00Z'::timestamptz+(t-200)*INTERVAL '1 hour',1
FROM generate_series(1,40)n CROSS JOIN generate_series(201,250)t;
INSERT INTO "WorkReports"("Id","TaskId","Revision","SubmittedBy","Text","SubmittedAt","Decision","ReviewedBy","ReviewerName","ReviewedAt","IntervalsSnapshotJson","ReviewedIntervalsJson")
SELECT t."AcceptedReportId",t."Id",1,t."EmployeeId",'Синтетический принятый результат','2026-11-15T11:00:00Z',1,t."ManagerId",'Нагрузочный менеджер','2026-11-15T12:00:00Z',
jsonb_build_array(jsonb_build_object('Id',i."Id",'Start',i."Start",'End',i."End",'Version',i."Version"))::text,
jsonb_build_array(jsonb_build_object('Id',i."Id",'Start',i."Start",'End',i."End",'Version',i."Version"))::text
FROM "WorkTasks" t JOIN "WorkIntervals" i ON i."TaskId"=t."Id" WHERE t."Status"=4;
DO $$ BEGIN IF (SELECT count(*) FROM "WorkTasks")<>10000 THEN RAISE EXCEPTION 'The fixture must contain exactly 10000 tasks'; END IF; END $$;
COMMIT;
