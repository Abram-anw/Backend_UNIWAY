using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace UniWay.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class MakeRequestReviewAffairsUserNullable : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropPrimaryKey(
                name: "PK_RequestReviews",
                table: "RequestReviews");

            migrationBuilder.AlterColumn<string>(
                name: "AffairsUserID",
                table: "RequestReviews",
                type: "nvarchar(450)",
                maxLength: 450,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "nvarchar(450)");

            migrationBuilder.AddPrimaryKey(
                name: "PK_RequestReviews",
                table: "RequestReviews",
                columns: new[] { "RequestID", "FacultyStudentUserID" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropPrimaryKey(
                name: "PK_RequestReviews",
                table: "RequestReviews");

            migrationBuilder.AlterColumn<string>(
                name: "AffairsUserID",
                table: "RequestReviews",
                type: "nvarchar(450)",
                nullable: false,
                defaultValue: "",
                oldClrType: typeof(string),
                oldType: "nvarchar(450)",
                oldMaxLength: 450,
                oldNullable: true);

            migrationBuilder.AddPrimaryKey(
                name: "PK_RequestReviews",
                table: "RequestReviews",
                columns: new[] { "RequestID", "FacultyStudentUserID", "AffairsUserID" });
        }
    }
}
