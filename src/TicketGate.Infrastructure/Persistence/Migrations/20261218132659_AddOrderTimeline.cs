using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TicketGate.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddOrderTimeline : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Source",
                table: "PixNotifications",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                // Notifications recorded before the source was kept count as the webhook's, the usual way a Pix is heard of.
                defaultValue: "Webhook");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ChargeIssuedAt",
                table: "Orders",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "EndedAt",
                table: "Orders",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "PixNotificationRepeats",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    EndToEndId = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Txid = table.Column<string>(type: "character varying(35)", maxLength: 35, nullable: false),
                    ReceivedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Source = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PixNotificationRepeats", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PixNotificationRepeats_Txid",
                table: "PixNotificationRepeats",
                column: "Txid");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PixNotificationRepeats");

            migrationBuilder.DropColumn(
                name: "Source",
                table: "PixNotifications");

            migrationBuilder.DropColumn(
                name: "ChargeIssuedAt",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "EndedAt",
                table: "Orders");
        }
    }
}
