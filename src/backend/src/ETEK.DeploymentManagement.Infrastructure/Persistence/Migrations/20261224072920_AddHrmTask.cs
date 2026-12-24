using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ETEK.DeploymentManagement.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddHrmTask : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "hrm_task",
                schema: "app",
                columns: table => new
                {
                    HrmTaskId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    Title = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    TaskType = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    StatusCode = table.Column<int>(type: "integer", nullable: true),
                    StatusText = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    AssigneeHrmId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    AssigneeName = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    CreatedByName = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    StartDate = table.Column<DateOnly>(type: "date", nullable: true),
                    DueDate = table.Column<DateOnly>(type: "date", nullable: true),
                    DueTime = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    EstimatedHours = table.Column<decimal>(type: "numeric", nullable: true),
                    SolutionCode = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    SolutionName = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    ProspectiveProjectCode = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    ProspectiveProjectName = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    DeadlineStateText = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    FirstSeenAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LastSeenAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_hrm_task", x => x.HrmTaskId);
                });

            migrationBuilder.CreateIndex(
                name: "IX_hrm_task_AssigneeHrmId",
                schema: "app",
                table: "hrm_task",
                column: "AssigneeHrmId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "hrm_task",
                schema: "app");
        }
    }
}
