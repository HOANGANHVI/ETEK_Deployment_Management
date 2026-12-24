using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ETEK.DeploymentManagement.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddHrmMeeting : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "hrm_meeting",
                schema: "app",
                columns: table => new
                {
                    HrmMeetingId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    Name = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    TypeName = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    StatusCode = table.Column<int>(type: "integer", nullable: true),
                    StatusName = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    Location = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    RoomName = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    StartDate = table.Column<DateOnly>(type: "date", nullable: true),
                    StartTime = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    EndDate = table.Column<DateOnly>(type: "date", nullable: true),
                    EndTime = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    DurationMinutes = table.Column<int>(type: "integer", nullable: true),
                    CustomerName = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    Creator = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    FirstSeenAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    LastSeenAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_hrm_meeting", x => x.HrmMeetingId);
                });

            migrationBuilder.CreateTable(
                name: "hrm_meeting_member",
                schema: "app",
                columns: table => new
                {
                    HrmMeetingId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    EmployeeHrmId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Name = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    Role = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    AttendanceStatus = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_hrm_meeting_member", x => new { x.HrmMeetingId, x.EmployeeHrmId });
                });

            migrationBuilder.CreateIndex(
                name: "IX_hrm_meeting_member_EmployeeHrmId",
                schema: "app",
                table: "hrm_meeting_member",
                column: "EmployeeHrmId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "hrm_meeting",
                schema: "app");

            migrationBuilder.DropTable(
                name: "hrm_meeting_member",
                schema: "app");
        }
    }
}
