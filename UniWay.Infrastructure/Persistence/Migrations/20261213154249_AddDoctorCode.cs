using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace UniWay.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddDoctorCode : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Step 1: Add DoctorCode as nullable so existing rows do not collide on a default value.
            migrationBuilder.AddColumn<string>(
                name: "DoctorCode",
                table: "Doctors",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: true);

            // Step 2: Backfill existing doctor records with unique codes.
            migrationBuilder.Sql("""
                UPDATE d
                SET d.DoctorCode = N'DOC-DEV-001'
                FROM dbo.Doctors d
                INNER JOIN dbo.Users u ON u.UserID = d.DoctorUserID
                WHERE u.Username = N'doctor01' AND d.DoctorCode IS NULL;

                UPDATE d
                SET d.DoctorCode = N'DOC-DEV-002'
                FROM dbo.Doctors d
                INNER JOIN dbo.Users u ON u.UserID = d.DoctorUserID
                WHERE u.Username = N'doctoradmin01' AND d.DoctorCode IS NULL;

                UPDATE dbo.Doctors
                SET DoctorCode = CONCAT(N'DOC-', LEFT(REPLACE(DoctorUserID, N'-', N''), 12))
                WHERE DoctorCode IS NULL;
                """);

            // Step 3: Enforce NOT NULL now that all existing records are populated.
            migrationBuilder.AlterColumn<string>(
                name: "DoctorCode",
                table: "Doctors",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "nvarchar(50)",
                oldMaxLength: 50,
                oldNullable: true);

            // Step 4: Create unique index matching FacultyStudents.StudentCode and StudentAffairs.EmployeeNumber.
            migrationBuilder.CreateIndex(
                name: "UQ_Doctors_DoctorCode",
                table: "Doctors",
                column: "DoctorCode",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "UQ_Doctors_DoctorCode",
                table: "Doctors");

            migrationBuilder.DropColumn(
                name: "DoctorCode",
                table: "Doctors");
        }
    }
}
