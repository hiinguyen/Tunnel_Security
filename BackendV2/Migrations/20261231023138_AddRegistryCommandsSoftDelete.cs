using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BackendV2.Migrations
{
    /// <inheritdoc />
    public partial class AddRegistryCommandsSoftDelete : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "DeletedAt",
                table: "Nodes",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DeletedBy",
                table: "Nodes",
                type: "nvarchar(128)",
                maxLength: 128,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Occurrences",
                table: "Alerts",
                type: "int",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.CreateTable(
                name: "Commands",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    LineId = table.Column<int>(type: "int", nullable: false),
                    Node = table.Column<int>(type: "int", nullable: false),
                    Op = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    Kind = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                    ArgsJson = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    Stage = table.Column<int>(type: "int", nullable: false),
                    GatewayState = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: true),
                    Attempts = table.Column<int>(type: "int", nullable: false),
                    Code = table.Column<int>(type: "int", nullable: true),
                    Reason = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    ResultJson = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Until = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    FinishedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Commands", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "LineRegistries",
                columns: table => new
                {
                    LineId = table.Column<int>(type: "int", nullable: false),
                    Rev = table.Column<long>(type: "bigint", nullable: false),
                    SentRev = table.Column<long>(type: "bigint", nullable: false),
                    ReportedRev = table.Column<long>(type: "bigint", nullable: true),
                    ReportedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    NeedsReconcile = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LineRegistries", x => x.LineId);
                    table.ForeignKey(
                        name: "FK_LineRegistries_Lines_LineId",
                        column: x => x.LineId,
                        principalTable: "Lines",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "NodeRegistrations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    LineId = table.Column<int>(type: "int", nullable: false),
                    PiUid = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    NhUid = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    RequestedNhUid = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    RejectedNhUid = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    JoinReason = table.Column<int>(type: "int", nullable: false),
                    PreviousNode = table.Column<int>(type: "int", nullable: true),
                    Ip = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    FirstHelloAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    LastRequestAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    HelloCount = table.Column<int>(type: "int", nullable: false),
                    IsAwaitingDecision = table.Column<bool>(type: "bit", nullable: false),
                    Decision = table.Column<int>(type: "int", nullable: false),
                    DecidedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    DecidedBy = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    DecisionRev = table.Column<long>(type: "bigint", nullable: true),
                    NodeByteId = table.Column<short>(type: "smallint", nullable: true),
                    NodeId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_NodeRegistrations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_NodeRegistrations_Lines_LineId",
                        column: x => x.LineId,
                        principalTable: "Lines",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Commands_FinishedAt",
                table: "Commands",
                column: "FinishedAt");

            migrationBuilder.CreateIndex(
                name: "IX_Commands_LineId_CreatedAt",
                table: "Commands",
                columns: new[] { "LineId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_NodeRegistrations_LineId_PiUid",
                table: "NodeRegistrations",
                columns: new[] { "LineId", "PiUid" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_NodeRegistrations_NodeId",
                table: "NodeRegistrations",
                column: "NodeId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Commands");

            migrationBuilder.DropTable(
                name: "LineRegistries");

            migrationBuilder.DropTable(
                name: "NodeRegistrations");

            migrationBuilder.DropColumn(
                name: "DeletedAt",
                table: "Nodes");

            migrationBuilder.DropColumn(
                name: "DeletedBy",
                table: "Nodes");

            migrationBuilder.DropColumn(
                name: "Occurrences",
                table: "Alerts");
        }
    }
}
