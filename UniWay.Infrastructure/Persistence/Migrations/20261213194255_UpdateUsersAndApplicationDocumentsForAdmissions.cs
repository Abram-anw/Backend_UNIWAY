using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace UniWay.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class UpdateUsersAndApplicationDocumentsForAdmissions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // UQ_Users_Email and UQ_Users_Username exist as UNIQUE constraints in the live UNIWAY database.
            // Drop them safely whether defined as a UNIQUE constraint or a standalone unique index.
            migrationBuilder.Sql("""
                IF EXISTS (SELECT 1 FROM sys.key_constraints WHERE name = N'UQ_Users_Email' AND parent_object_id = OBJECT_ID(N'dbo.Users'))
                    ALTER TABLE [dbo].[Users] DROP CONSTRAINT [UQ_Users_Email];
                ELSE IF EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UQ_Users_Email' AND object_id = OBJECT_ID(N'dbo.Users'))
                    DROP INDEX [UQ_Users_Email] ON [dbo].[Users];

                IF EXISTS (SELECT 1 FROM sys.key_constraints WHERE name = N'UQ_Users_Username' AND parent_object_id = OBJECT_ID(N'dbo.Users'))
                    ALTER TABLE [dbo].[Users] DROP CONSTRAINT [UQ_Users_Username];
                ELSE IF EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UQ_Users_Username' AND object_id = OBJECT_ID(N'dbo.Users'))
                    DROP INDEX [UQ_Users_Username] ON [dbo].[Users];
                """);

            migrationBuilder.AlterColumn<string>(
                name: "Username",
                table: "Users",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "nvarchar(100)",
                oldMaxLength: 100);

            migrationBuilder.AlterColumn<string>(
                name: "PasswordHash",
                table: "Users",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "nvarchar(500)",
                oldMaxLength: 500);

            migrationBuilder.AlterColumn<string>(
                name: "Email",
                table: "Users",
                type: "nvarchar(256)",
                maxLength: 256,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "nvarchar(256)",
                oldMaxLength: 256);

            migrationBuilder.AddColumn<string>(
                name: "RejectionReason",
                table: "ApplicationDocuments",
                type: "nvarchar(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.Sql("""
                IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_ApplicationDocuments_ApplicationID' AND object_id = OBJECT_ID(N'dbo.ApplicationDocuments'))
                    CREATE NONCLUSTERED INDEX [IX_ApplicationDocuments_ApplicationID] ON [dbo].[ApplicationDocuments] ([ApplicationID]);
                """);

            migrationBuilder.CreateIndex(
                name: "UQ_Users_Email",
                table: "Users",
                column: "Email",
                unique: true,
                filter: "[Email] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "UQ_Users_Username",
                table: "Users",
                column: "Username",
                unique: true,
                filter: "[Username] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "UQ_Users_Email",
                table: "Users");

            migrationBuilder.DropIndex(
                name: "UQ_Users_Username",
                table: "Users");

            migrationBuilder.Sql("""
                IF EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_ApplicationDocuments_ApplicationID' AND object_id = OBJECT_ID(N'dbo.ApplicationDocuments'))
                    DROP INDEX [IX_ApplicationDocuments_ApplicationID] ON [dbo].[ApplicationDocuments];
                """);

            migrationBuilder.DropColumn(
                name: "RejectionReason",
                table: "ApplicationDocuments");

            migrationBuilder.AlterColumn<string>(
                name: "Username",
                table: "Users",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: false,
                defaultValue: "",
                oldClrType: typeof(string),
                oldType: "nvarchar(100)",
                oldMaxLength: 100,
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "PasswordHash",
                table: "Users",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: false,
                defaultValue: "",
                oldClrType: typeof(string),
                oldType: "nvarchar(500)",
                oldMaxLength: 500,
                oldNullable: true);

            migrationBuilder.AlterColumn<string>(
                name: "Email",
                table: "Users",
                type: "nvarchar(256)",
                maxLength: 256,
                nullable: false,
                defaultValue: "",
                oldClrType: typeof(string),
                oldType: "nvarchar(256)",
                oldMaxLength: 256,
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "UQ_Users_Email",
                table: "Users",
                column: "Email",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UQ_Users_Username",
                table: "Users",
                column: "Username",
                unique: true);
        }
    }
}
