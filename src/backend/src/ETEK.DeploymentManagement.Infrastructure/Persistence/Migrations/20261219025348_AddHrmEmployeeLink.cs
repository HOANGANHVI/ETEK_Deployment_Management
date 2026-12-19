using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ETEK.DeploymentManagement.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddHrmEmployeeLink : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "hrm_employee_link",
                schema: "app",
                columns: table => new
                {
                    HrmEmployeeId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    HrmName = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    SysEmployeeId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Method = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    ProposedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    DecidedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    DecidedBy = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_hrm_employee_link", x => x.HrmEmployeeId);
                });

            migrationBuilder.CreateIndex(
                name: "IX_hrm_employee_link_SysEmployeeId",
                schema: "app",
                table: "hrm_employee_link",
                column: "SysEmployeeId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "hrm_employee_link",
                schema: "app");
        }
    }
}
