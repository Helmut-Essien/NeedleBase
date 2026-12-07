using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NeedleBase.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class OwedIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_Orders_BusinessId_Status_CustomerId",
                table: "Orders",
                columns: new[] { "BusinessId", "Status", "CustomerId" });

            // Filtered covering index for who-owes-me balance sums. Kept out of the EF model so the
            // existing unfiltered IX_Payments_BusinessId_OrderId (needed for voided-inclusive lists) stays.
            migrationBuilder.Sql("""
                CREATE INDEX "IX_Payments_BusinessId_OrderId_Active"
                ON "Payments" ("BusinessId", "OrderId")
                INCLUDE ("Amount")
                WHERE NOT "IsVoided";
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""DROP INDEX IF EXISTS "IX_Payments_BusinessId_OrderId_Active";""");

            migrationBuilder.DropIndex(
                name: "IX_Orders_BusinessId_Status_CustomerId",
                table: "Orders");
        }
    }
}
