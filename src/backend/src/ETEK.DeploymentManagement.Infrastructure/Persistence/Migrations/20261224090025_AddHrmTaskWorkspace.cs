using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ETEK.DeploymentManagement.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddHrmTaskWorkspace : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "WorkspaceId",
                schema: "app",
                table: "hrm_task",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "WorkspaceName",
                schema: "app",
                table: "hrm_task",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "WorkspaceId",
                schema: "app",
                table: "hrm_task");

            migrationBuilder.DropColumn(
                name: "WorkspaceName",
                schema: "app",
                table: "hrm_task");
        }
    }
}
