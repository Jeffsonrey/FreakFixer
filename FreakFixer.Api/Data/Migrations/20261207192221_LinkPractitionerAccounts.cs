using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FreakFixer.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class LinkPractitionerAccounts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "AccountEmail",
                table: "Practitioners",
                type: "nvarchar(256)",
                maxLength: 256,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "UserId",
                table: "Practitioners",
                type: "nvarchar(450)",
                maxLength: 450,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Practitioners_UserId",
                table: "Practitioners",
                column: "UserId",
                unique: true,
                filter: "[UserId] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Practitioners_UserId",
                table: "Practitioners");

            migrationBuilder.DropColumn(
                name: "AccountEmail",
                table: "Practitioners");

            migrationBuilder.DropColumn(
                name: "UserId",
                table: "Practitioners");
        }
    }
}
