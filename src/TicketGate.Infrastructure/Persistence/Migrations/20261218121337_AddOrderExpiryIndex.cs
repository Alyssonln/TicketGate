using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TicketGate.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddOrderExpiryIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_Orders_ExpiresAt_AwaitingPayment",
                table: "Orders",
                column: "ExpiresAt",
                filter: "\"Status\" = 'AwaitingPayment'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Orders_ExpiresAt_AwaitingPayment",
                table: "Orders");
        }
    }
}
