using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Jw.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Phase9Building3D : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ProjectViews3D",
                columns: table => new
                {
                    ProjectId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    FloorHeight = table.Column<double>(type: "float", nullable: true),
                    FloorOrderJson = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    OffsetsJson = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    ModifiedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ModifiedByName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProjectViews3D", x => x.ProjectId);
                    table.ForeignKey(
                        name: "FK_ProjectViews3D_Projects_ProjectId",
                        column: x => x.ProjectId,
                        principalTable: "Projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ProjectViews3D");
        }
    }
}
