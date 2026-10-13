using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using SimulationPlatform.Infrastructure.Persistence;

#nullable disable

namespace SimulationPlatform.Infrastructure.Persistence.Migrations;

[DbContext(typeof(PlatformDbContext))]
[Migration("20261012090000_RoleAssignmentHistory")]
public sealed class RoleAssignmentHistory : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_role_assignments_SessionId_TeamId_UserId_RoleCode",
            schema: "runtime",
            table: "role_assignments");

        migrationBuilder.CreateIndex(
            name: "IX_role_assignments_SessionId_TeamId_UserId_RoleCode",
            schema: "runtime",
            table: "role_assignments",
            columns: new[] { "SessionId", "TeamId", "UserId", "RoleCode" },
            unique: true,
            filter: "\"RevokedAt\" IS NULL");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_role_assignments_SessionId_TeamId_UserId_RoleCode",
            schema: "runtime",
            table: "role_assignments");

        migrationBuilder.CreateIndex(
            name: "IX_role_assignments_SessionId_TeamId_UserId_RoleCode",
            schema: "runtime",
            table: "role_assignments",
            columns: new[] { "SessionId", "TeamId", "UserId", "RoleCode" },
            unique: true);
    }
}
