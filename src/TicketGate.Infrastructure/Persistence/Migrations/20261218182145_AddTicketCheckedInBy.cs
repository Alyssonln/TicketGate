using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TicketGate.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddTicketCheckedInBy : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "CheckedInBy",
                table: "Tickets",
                type: "uuid",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CheckedInBy",
                table: "Tickets");
        }
    }
}
