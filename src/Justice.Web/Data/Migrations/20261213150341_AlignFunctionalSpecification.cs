using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Justice.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class AlignFunctionalSpecification : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Never round or truncate existing money/coefficient values silently.
            migrationBuilder.Sql("""
                DO $$ BEGIN
                  IF EXISTS(SELECT 1 FROM "WorkTasks" WHERE "Coefficient"<>round("Coefficient",4) OR "Coefficient">99999999.9999)
                     OR EXISTS(SELECT 1 FROM "ScaleOptions" WHERE "Coefficient"<>round("Coefficient",4) OR "Coefficient">99999999.9999)
                     OR EXISTS(SELECT 1 FROM "PaymentRevisions" WHERE "Salary"<>round("Salary",2) OR "Salary">9999999999999999.99 OR "Bonus"<>round("Bonus",2) OR "Bonus">9999999999999999.99)
                  THEN RAISE EXCEPTION 'Legacy precision is incompatible. Preserve a backup and review these values before migration.'; END IF;
                END $$;
                """);

            migrationBuilder.AlterColumn<decimal>(
                name: "Coefficient",
                table: "WorkTasks",
                type: "numeric(12,4)",
                precision: 12,
                scale: 4,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "numeric");

            migrationBuilder.AddColumn<long>(
                name: "ActualMilliseconds",
                table: "WorkTasks",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AttributesJson",
                table: "WorkTasks",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<decimal>(
                name: "WeightedMilliseconds",
                table: "WorkTasks",
                type: "numeric(28,4)",
                precision: 28,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "IntervalsSnapshotJson",
                table: "WorkReports",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "ReviewedIntervalsJson",
                table: "WorkReports",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ApprovedAt",
                table: "ScaleVersions",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ApprovedBy",
                table: "ScaleVersions",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AttributeDefinitionsJson",
                table: "ScaleVersions",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<long>(
                name: "Version",
                table: "ScaleVersions",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AlterColumn<decimal>(
                name: "Coefficient",
                table: "ScaleOptions",
                type: "numeric(12,4)",
                precision: 12,
                scale: 4,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "numeric");

            migrationBuilder.AddColumn<string>(
                name: "AttributesJson",
                table: "ScaleOptions",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<int>(
                name: "StatusCode",
                table: "RequestReceipts",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AlterColumn<decimal>(
                name: "Salary",
                table: "PaymentRevisions",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "numeric");

            migrationBuilder.AlterColumn<decimal>(
                name: "Bonus",
                table: "PaymentRevisions",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: true,
                oldClrType: typeof(decimal),
                oldType: "numeric",
                oldNullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Client",
                table: "ApiSessions",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "CreatedAt",
                table: "ApiSessions",
                type: "timestamp with time zone",
                nullable: false,
                defaultValue: new DateTimeOffset(new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)));

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "RevokedAt",
                table: "ApiSessions",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AccessReason",
                table: "Accounts",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "RequirePasswordChange",
                table: "Accounts",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "RolesMask",
                table: "Accounts",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<long>(
                name: "Version",
                table: "Accounts",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.Sql("""
                UPDATE "Accounts" SET "RolesMask"=1 << "Role", "Version"=1;
                INSERT INTO "DirectorDepartments"("DirectorId","DepartmentId")
                  SELECT "Id","DepartmentId" FROM "Accounts" WHERE "Role"=3 AND "DepartmentId" IS NOT NULL
                  ON CONFLICT DO NOTHING;
                UPDATE "ApiSessions" SET "RevokedAt"=CURRENT_TIMESTAMP, "CreatedAt"="ExpiresAt"-INTERVAL '8 hours',"Client"='DESKTOP';
                UPDATE "RequestReceipts" SET "StatusCode"=200;
                UPDATE "ScaleVersions" SET "Version"=1,"ApprovedAt"="EffectiveAt","ApprovedBy"=CASE WHEN "EffectiveAt" IS NOT NULL THEN "AuthorId" END,
                  "AttributeDefinitionsJson"='[{"Code":"NOVELTY","Name":"Новизна","Values":[{"Code":"TYPICAL","Name":"Типовая"},{"Code":"NEW","Name":"Новая"}]},{"Code":"QUALIFICATION","Name":"Квалификация","Values":[{"Code":"BASIC","Name":"Базовая"},{"Code":"HIGH","Name":"Повышенная"}]}]';
                UPDATE "ScaleOptions" SET "AttributesJson"=jsonb_build_object('NOVELTY',CASE "Novelty" WHEN 'Типовая' THEN 'TYPICAL' WHEN 'Новая' THEN 'NEW' ELSE "Novelty" END,'QUALIFICATION',CASE "Qualification" WHEN 'Базовая' THEN 'BASIC' WHEN 'Повышенная' THEN 'HIGH' ELSE "Qualification" END)::text;
                UPDATE "WorkTasks" t SET "AttributesJson"=COALESCE((SELECT o."AttributesJson" FROM "ScaleOptions" o WHERE o."Id"=t."ScaleOptionId"),'{}'),
                  "ActualMilliseconds"=CASE WHEN "ActualHours" IS NOT NULL THEN round("ActualHours"*3600000)::bigint END,
                  "WeightedMilliseconds"=CASE WHEN "ActualHours" IS NOT NULL THEN round("ActualHours"*3600000)*"Coefficient" END;
                CREATE OR REPLACE FUNCTION pg_temp.justice_intervals_at(task_id uuid, instant timestamptz)
                RETURNS jsonb LANGUAGE sql AS $fn$
                  SELECT COALESCE(jsonb_agg(jsonb_build_object('Id',x."Id",'Start',x.start_at,'End',x.end_at,'Version',x.version_at) ORDER BY x.start_at,x."Id"),'[]'::jsonb)
                  FROM (
                    SELECT i."Id",
                      COALESCE((a.previous->>'Start')::timestamptz,i."Start") AS start_at,
                      CASE WHEN a.previous IS NOT NULL THEN (a.previous->>'End')::timestamptz ELSE i."End" END AS end_at,
                      GREATEST(1,i."Version"-(SELECT count(*) FROM "Audit" z WHERE z."Action"='interval_corrected' AND z."Target"=i."Id"::text AND z."OccurredAt">instant)) AS version_at
                    FROM "WorkIntervals" i
                    LEFT JOIN LATERAL (SELECT z."Details"::jsonb->'previous' AS previous FROM "Audit" z
                      WHERE z."Action"='interval_corrected' AND z."Target"=i."Id"::text AND z."OccurredAt">instant
                      ORDER BY z."OccurredAt",z."Id" LIMIT 1) a ON true
                    WHERE i."TaskId"=task_id
                  ) x WHERE x.start_at<=instant AND x.end_at<=instant
                $fn$;
                UPDATE "WorkReports" r SET "IntervalsSnapshotJson"=pg_temp.justice_intervals_at(r."TaskId",r."SubmittedAt")::text,
                  "ReviewedIntervalsJson"=CASE WHEN r."ReviewedAt" IS NULL THEN '[]' ELSE pg_temp.justice_intervals_at(r."TaskId",r."ReviewedAt")::text END;
                DROP FUNCTION pg_temp.justice_intervals_at(uuid,timestamptz);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ActualMilliseconds",
                table: "WorkTasks");

            migrationBuilder.DropColumn(
                name: "AttributesJson",
                table: "WorkTasks");

            migrationBuilder.DropColumn(
                name: "WeightedMilliseconds",
                table: "WorkTasks");

            migrationBuilder.DropColumn(
                name: "IntervalsSnapshotJson",
                table: "WorkReports");

            migrationBuilder.DropColumn(
                name: "ReviewedIntervalsJson",
                table: "WorkReports");

            migrationBuilder.DropColumn(
                name: "ApprovedAt",
                table: "ScaleVersions");

            migrationBuilder.DropColumn(
                name: "ApprovedBy",
                table: "ScaleVersions");

            migrationBuilder.DropColumn(
                name: "AttributeDefinitionsJson",
                table: "ScaleVersions");

            migrationBuilder.DropColumn(
                name: "Version",
                table: "ScaleVersions");

            migrationBuilder.DropColumn(
                name: "AttributesJson",
                table: "ScaleOptions");

            migrationBuilder.DropColumn(
                name: "StatusCode",
                table: "RequestReceipts");

            migrationBuilder.DropColumn(
                name: "Client",
                table: "ApiSessions");

            migrationBuilder.DropColumn(
                name: "CreatedAt",
                table: "ApiSessions");

            migrationBuilder.DropColumn(
                name: "RevokedAt",
                table: "ApiSessions");

            migrationBuilder.DropColumn(
                name: "AccessReason",
                table: "Accounts");

            migrationBuilder.DropColumn(
                name: "RequirePasswordChange",
                table: "Accounts");

            migrationBuilder.DropColumn(
                name: "RolesMask",
                table: "Accounts");

            migrationBuilder.DropColumn(
                name: "Version",
                table: "Accounts");

            migrationBuilder.AlterColumn<decimal>(
                name: "Coefficient",
                table: "WorkTasks",
                type: "numeric",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "numeric(12,4)",
                oldPrecision: 12,
                oldScale: 4);

            migrationBuilder.AlterColumn<decimal>(
                name: "Coefficient",
                table: "ScaleOptions",
                type: "numeric",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "numeric(12,4)",
                oldPrecision: 12,
                oldScale: 4);

            migrationBuilder.AlterColumn<decimal>(
                name: "Salary",
                table: "PaymentRevisions",
                type: "numeric",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "numeric(18,2)",
                oldPrecision: 18,
                oldScale: 2);

            migrationBuilder.AlterColumn<decimal>(
                name: "Bonus",
                table: "PaymentRevisions",
                type: "numeric",
                nullable: true,
                oldClrType: typeof(decimal),
                oldType: "numeric(18,2)",
                oldPrecision: 18,
                oldScale: 2,
                oldNullable: true);
        }
    }
}
