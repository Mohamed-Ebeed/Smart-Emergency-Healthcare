using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartEmergency.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddUniqueActiveHospitalAssignment : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "ActiveEmergencyRequestId",
                table: "EmergencyHospitalAssignments",
                type: "bigint",
                nullable: false,
                computedColumnSql: "CASE WHEN [AssignmentStatus] IN (N'Pending', N'Accepted') THEN [EmergencyRequestId] ELSE -[EmergencyHospitalAssignmentId] END",
                stored: true);

            migrationBuilder.CreateIndex(
                name: "IX_EmergencyHospitalAssignments_ActiveEmergencyRequestId",
                table: "EmergencyHospitalAssignments",
                column: "ActiveEmergencyRequestId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_EmergencyHospitalAssignments_ActiveEmergencyRequestId",
                table: "EmergencyHospitalAssignments");

            migrationBuilder.DropColumn(
                name: "ActiveEmergencyRequestId",
                table: "EmergencyHospitalAssignments");
        }
    }
}
