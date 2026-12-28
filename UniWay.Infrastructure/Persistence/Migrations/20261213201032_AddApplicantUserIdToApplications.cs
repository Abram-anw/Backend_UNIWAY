using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace UniWay.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddApplicantUserIdToApplications : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ApplicantUserID",
                table: "ApplicantApplications",
                type: "nvarchar(450)",
                maxLength: 450,
                nullable: false);

            migrationBuilder.CreateIndex(
                name: "UQ_ApplicantApplications_ApplicantUserID",
                table: "ApplicantApplications",
                column: "ApplicantUserID",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_ApplicantApplications_Applicants",
                table: "ApplicantApplications",
                column: "ApplicantUserID",
                principalTable: "Applicants",
                principalColumn: "ApplicantUserID",
                onDelete: ReferentialAction.NoAction);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_ApplicantApplications_Applicants",
                table: "ApplicantApplications");

            migrationBuilder.DropIndex(
                name: "UQ_ApplicantApplications_ApplicantUserID",
                table: "ApplicantApplications");

            migrationBuilder.DropColumn(
                name: "ApplicantUserID",
                table: "ApplicantApplications");
        }
    }
}
