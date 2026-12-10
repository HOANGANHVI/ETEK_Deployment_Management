using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ETEK.DeploymentManagement.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialSysMirror : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "app");

            migrationBuilder.CreateTable(
                name: "sync_run",
                schema: "app",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Dataset = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Trigger = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    StartedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    FinishedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Pages = table.Column<int>(type: "integer", nullable: false),
                    Fetched = table.Column<int>(type: "integer", nullable: false),
                    Inserted = table.Column<int>(type: "integer", nullable: false),
                    Updated = table.Column<int>(type: "integer", nullable: false),
                    Unchanged = table.Column<int>(type: "integer", nullable: false),
                    SkippedNoId = table.Column<int>(type: "integer", nullable: false),
                    Duplicates = table.Column<int>(type: "integer", nullable: false),
                    ErrorCode = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    ErrorMessage = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_sync_run", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "sys_record",
                schema: "app",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Dataset = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    SysId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    ParentSysId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    PayloadJson = table.Column<string>(type: "text", nullable: false),
                    PayloadHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    FirstSeenAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LastSeenAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LastChangedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_sys_record", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "sys_record_revision",
                schema: "app",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    SysRecordId = table.Column<Guid>(type: "uuid", nullable: false),
                    PayloadHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    PayloadJson = table.Column<string>(type: "text", nullable: false),
                    CapturedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_sys_record_revision", x => x.Id);
                    table.ForeignKey(
                        name: "FK_sys_record_revision_sys_record_SysRecordId",
                        column: x => x.SysRecordId,
                        principalSchema: "app",
                        principalTable: "sys_record",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_sync_run_Dataset_StartedAt",
                schema: "app",
                table: "sync_run",
                columns: new[] { "Dataset", "StartedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_sys_record_Dataset_ParentSysId",
                schema: "app",
                table: "sys_record",
                columns: new[] { "Dataset", "ParentSysId" });

            migrationBuilder.CreateIndex(
                name: "IX_sys_record_Dataset_SysId",
                schema: "app",
                table: "sys_record",
                columns: new[] { "Dataset", "SysId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_sys_record_revision_SysRecordId_CapturedAt",
                schema: "app",
                table: "sys_record_revision",
                columns: new[] { "SysRecordId", "CapturedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "sync_run",
                schema: "app");

            migrationBuilder.DropTable(
                name: "sys_record_revision",
                schema: "app");

            migrationBuilder.DropTable(
                name: "sys_record",
                schema: "app");
        }
    }
}
