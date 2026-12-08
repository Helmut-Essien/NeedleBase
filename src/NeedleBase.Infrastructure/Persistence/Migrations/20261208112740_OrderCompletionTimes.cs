using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NeedleBase.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class OrderCompletionTimes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "CollectedAtUtc",
                table: "Orders",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ReadyAtUtc",
                table: "Orders",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ReadyByUserId",
                table: "Orders",
                type: "character varying(450)",
                maxLength: 450,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Orders_BusinessId_ReadyAtUtc",
                table: "Orders",
                columns: new[] { "BusinessId", "ReadyAtUtc" });

            // Backfill from activity log (latest Ready / Collected per order). ReadyByUserId uses the
            // current assignee as a best effort — assignment history at Ready time is not reconstructed.
            // Orders without matching audit rows stay null and are left out of Finished figures.
            migrationBuilder.Sql("""
                UPDATE "Orders" o
                SET "ReadyAtUtc" = s."OccurredAtUtc",
                    "ReadyByUserId" = o."AssignedToUserId"
                FROM (
                    SELECT DISTINCT ON ("OrderId") "OrderId", "OccurredAtUtc"
                    FROM "AuditEvents"
                    WHERE "Action" = 'order.status_changed'
                      AND "OrderId" IS NOT NULL
                      AND "ChangesJson" @> '[{"field":"Status","new":"Ready"}]'::jsonb
                    ORDER BY "OrderId", "OccurredAtUtc" DESC
                ) s
                WHERE o."Id" = s."OrderId"
                  AND o."Status" IN ('Ready', 'Collected');

                UPDATE "Orders" o
                SET "CollectedAtUtc" = s."OccurredAtUtc"
                FROM (
                    SELECT DISTINCT ON ("OrderId") "OrderId", "OccurredAtUtc"
                    FROM "AuditEvents"
                    WHERE "Action" = 'order.status_changed'
                      AND "OrderId" IS NOT NULL
                      AND "ChangesJson" @> '[{"field":"Status","new":"Collected"}]'::jsonb
                    ORDER BY "OrderId", "OccurredAtUtc" DESC
                ) s
                WHERE o."Id" = s."OrderId"
                  AND o."Status" = 'Collected';
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Orders_BusinessId_ReadyAtUtc",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "CollectedAtUtc",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "ReadyAtUtc",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "ReadyByUserId",
                table: "Orders");
        }
    }
}
