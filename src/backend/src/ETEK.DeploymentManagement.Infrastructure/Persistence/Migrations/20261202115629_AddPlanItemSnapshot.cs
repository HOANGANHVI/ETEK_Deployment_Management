using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ETEK.DeploymentManagement.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPlanItemSnapshot : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "plan_item_snapshot",
                schema: "app",
                columns: table => new
                {
                    ProjectId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    ItemId = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    IsLeaf = table.Column<bool>(type: "boolean", nullable: false),
                    AssigneeIdsJson = table.Column<string>(type: "text", nullable: true),
                    PlanDueDate = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    LastState = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    FirstObservedState = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    FirstObservedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LastObservedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    OverdueEpisodes = table.Column<int>(type: "integer", nullable: false),
                    FirstOverdueAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DoneObservedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DoneLate = table.Column<bool>(type: "boolean", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_plan_item_snapshot", x => new { x.ProjectId, x.ItemId });
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "plan_item_snapshot",
                schema: "app");
        }
    }
}
