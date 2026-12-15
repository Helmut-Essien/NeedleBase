using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NeedleBase.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CustomerVisitIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_Payments_BusinessId_CustomerId_RecordedAtUtc",
                table: "Payments",
                columns: new[] { "BusinessId", "CustomerId", "RecordedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_Orders_BusinessId_CustomerId_CreatedAtUtc",
                table: "Orders",
                columns: new[] { "BusinessId", "CustomerId", "CreatedAtUtc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Payments_BusinessId_CustomerId_RecordedAtUtc",
                table: "Payments");

            migrationBuilder.DropIndex(
                name: "IX_Orders_BusinessId_CustomerId_CreatedAtUtc",
                table: "Orders");
        }
    }
}
