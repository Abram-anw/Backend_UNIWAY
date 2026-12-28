using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace UniWay.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddUniqueRequestIdToRequestReviews : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "UQ_RequestReviews_RequestID",
                table: "RequestReviews",
                column: "RequestID",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "UQ_RequestReviews_RequestID",
                table: "RequestReviews");
        }
    }
}
