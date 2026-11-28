using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SimulationPlatform.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class DecisionSlotsAndCorrections : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "decision_slots",
                schema: "runtime",
                columns: table => new
                {
                    SessionId = table.Column<Guid>(type: "uuid", nullable: false),
                    TeamId = table.Column<Guid>(type: "uuid", nullable: false),
                    Period = table.Column<int>(type: "integer", nullable: false),
                    ActionCode = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    RoleCode = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    DesignatedUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    AssignmentId = table.Column<Guid>(type: "uuid", nullable: false),
                    Generation = table.Column<long>(type: "bigint", nullable: false),
                    ConfirmationId = table.Column<Guid>(type: "uuid", nullable: true),
                    Version = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_decision_slots", x => new { x.SessionId, x.TeamId, x.Period, x.ActionCode });
                    table.ForeignKey(
                        name: "FK_decision_slots_action_submissions_ConfirmationId",
                        column: x => x.ConfirmationId,
                        principalSchema: "runtime",
                        principalTable: "action_submissions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_decision_slots_sessions_SessionId",
                        column: x => x.SessionId,
                        principalSchema: "runtime",
                        principalTable: "sessions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_decision_slots_teams_TeamId",
                        column: x => x.TeamId,
                        principalSchema: "runtime",
                        principalTable: "teams",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "decision_slot_corrections",
                schema: "runtime",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    SessionId = table.Column<Guid>(type: "uuid", nullable: false),
                    TeamId = table.Column<Guid>(type: "uuid", nullable: false),
                    Period = table.Column<int>(type: "integer", nullable: false),
                    ActionCode = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Generation = table.Column<long>(type: "bigint", nullable: false),
                    VoidedSubmissionId = table.Column<Guid>(type: "uuid", nullable: false),
                    InstructorUserId = table.Column<Guid>(type: "uuid", nullable: false),
                    Reason = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    IdempotencyKey = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    ReopenedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_decision_slot_corrections", x => x.Id);
                    table.ForeignKey(
                        name: "FK_decision_slot_corrections_action_submissions_VoidedSubmissi~",
                        column: x => x.VoidedSubmissionId,
                        principalSchema: "runtime",
                        principalTable: "action_submissions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_decision_slot_corrections_decision_slots_SessionId_TeamId_P~",
                        columns: x => new { x.SessionId, x.TeamId, x.Period, x.ActionCode },
                        principalSchema: "runtime",
                        principalTable: "decision_slots",
                        principalColumns: new[] { "SessionId", "TeamId", "Period", "ActionCode" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_decision_slot_corrections_InstructorUserId_IdempotencyKey",
                schema: "runtime",
                table: "decision_slot_corrections",
                columns: new[] { "InstructorUserId", "IdempotencyKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_decision_slot_corrections_SessionId_TeamId_Period_ActionCod~",
                schema: "runtime",
                table: "decision_slot_corrections",
                columns: new[] { "SessionId", "TeamId", "Period", "ActionCode", "Generation" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_decision_slot_corrections_VoidedSubmissionId",
                schema: "runtime",
                table: "decision_slot_corrections",
                column: "VoidedSubmissionId");

            migrationBuilder.CreateIndex(
                name: "IX_decision_slots_ConfirmationId",
                schema: "runtime",
                table: "decision_slots",
                column: "ConfirmationId");

            migrationBuilder.CreateIndex(
                name: "IX_decision_slots_TeamId",
                schema: "runtime",
                table: "decision_slots",
                column: "TeamId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $migration$
                BEGIN
                    IF EXISTS (SELECT 1 FROM runtime.decision_slots)
                       OR EXISTS (SELECT 1 FROM runtime.decision_slot_corrections) THEN
                        RAISE EXCEPTION 'Cannot remove decision-slot history: archive or restore the database through an explicit retention procedure.';
                    END IF;
                END $migration$;
                """);
            migrationBuilder.DropTable(
                name: "decision_slot_corrections",
                schema: "runtime");

            migrationBuilder.DropTable(
                name: "decision_slots",
                schema: "runtime");
        }
    }
}
