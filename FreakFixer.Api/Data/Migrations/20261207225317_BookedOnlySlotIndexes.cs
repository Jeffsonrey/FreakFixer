using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace FreakFixer.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class BookedOnlySlotIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Appointments_ClientId_StartUtc",
                table: "Appointments");

            migrationBuilder.DropIndex(
                name: "IX_Appointments_PractitionerId_StartUtc",
                table: "Appointments");

            migrationBuilder.CreateIndex(
                name: "IX_Appointments_ClientId_StartUtc",
                table: "Appointments",
                columns: new[] { "ClientId", "StartUtc" },
                unique: true,
                filter: "[Status] = 0");

            migrationBuilder.CreateIndex(
                name: "IX_Appointments_PractitionerId_StartUtc",
                table: "Appointments",
                columns: new[] { "PractitionerId", "StartUtc" },
                unique: true,
                filter: "[Status] = 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Appointments_ClientId_StartUtc",
                table: "Appointments");

            migrationBuilder.DropIndex(
                name: "IX_Appointments_PractitionerId_StartUtc",
                table: "Appointments");

            migrationBuilder.CreateIndex(
                name: "IX_Appointments_ClientId_StartUtc",
                table: "Appointments",
                columns: new[] { "ClientId", "StartUtc" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Appointments_PractitionerId_StartUtc",
                table: "Appointments",
                columns: new[] { "PractitionerId", "StartUtc" },
                unique: true);
        }
    }
}
