using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Jw.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Phase7SceneLayers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsDownPillar",
                table: "FloorLinkParts",
                type: "bit",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "IsDownPillar",
                table: "FloorLinkParts");
        }
    }
}
