using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SimulationPlatform.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ParticipantEpisodeHistory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_participants_SessionId_UserId",
                schema: "runtime",
                table: "participants");

            migrationBuilder.CreateIndex(
                name: "IX_participants_SessionId_UserId",
                schema: "runtime",
                table: "participants",
                columns: new[] { "SessionId", "UserId" },
                unique: true,
                filter: "\"Status\" = 'Active'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_participants_SessionId_UserId",
                schema: "runtime",
                table: "participants");

            migrationBuilder.CreateIndex(
                name: "IX_participants_SessionId_UserId",
                schema: "runtime",
                table: "participants",
                columns: new[] { "SessionId", "UserId" },
                unique: true);
        }
    }
}
