using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SimulationPlatform.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ParticipantLifecycle : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "LeftAt",
                schema: "runtime",
                table: "participants",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RemovalReason",
                schema: "runtime",
                table: "participants",
                type: "character varying(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "RemovedAt",
                schema: "runtime",
                table: "participants",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "RemovedByUserId",
                schema: "runtime",
                table: "participants",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Status",
                schema: "runtime",
                table: "participants",
                type: "character varying(24)",
                maxLength: 24,
                nullable: false,
                defaultValue: "Active");

            migrationBuilder.AddColumn<long>(
                name: "Version",
                schema: "runtime",
                table: "participants",
                type: "bigint",
                nullable: false,
                defaultValue: 1L);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "LeftAt",
                schema: "runtime",
                table: "participants");

            migrationBuilder.DropColumn(
                name: "RemovalReason",
                schema: "runtime",
                table: "participants");

            migrationBuilder.DropColumn(
                name: "RemovedAt",
                schema: "runtime",
                table: "participants");

            migrationBuilder.DropColumn(
                name: "RemovedByUserId",
                schema: "runtime",
                table: "participants");

            migrationBuilder.DropColumn(
                name: "Status",
                schema: "runtime",
                table: "participants");

            migrationBuilder.DropColumn(
                name: "Version",
                schema: "runtime",
                table: "participants");
        }
    }
}
