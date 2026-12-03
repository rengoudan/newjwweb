using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Jw.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Phase6DrawingStyles : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "DrawingStyles",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CustomerId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Source = table.Column<string>(type: "nvarchar(260)", maxLength: 260, nullable: false),
                    Created = table.Column<DateTime>(type: "datetime2", nullable: false),
                    LastUsed = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Uses = table.Column<int>(type: "int", nullable: false),
                    Fingerprint = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    BeamColor = table.Column<int>(type: "int", nullable: false),
                    PillarColor = table.Column<int>(type: "int", nullable: false),
                    PillarMethod = table.Column<int>(type: "int", nullable: false),
                    CuttingColor = table.Column<int>(type: "int", nullable: false),
                    CuttingMethod = table.Column<int>(type: "int", nullable: false),
                    DownPillarColor = table.Column<int>(type: "int", nullable: false),
                    LianjieColor = table.Column<int>(type: "int", nullable: false),
                    LianjieMethod = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DrawingStyles", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_DrawingStyles_CustomerId",
                table: "DrawingStyles",
                column: "CustomerId");

            migrationBuilder.CreateIndex(
                name: "IX_DrawingStyles_LastUsed",
                table: "DrawingStyles",
                column: "LastUsed");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "DrawingStyles");
        }
    }
}
