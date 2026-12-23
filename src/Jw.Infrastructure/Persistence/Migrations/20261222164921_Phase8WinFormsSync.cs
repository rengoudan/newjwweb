using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Jw.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Phase8WinFormsSync : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "NoDodaiBeamCode",
                table: "Projects",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "BeamWidth",
                table: "Materials",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "PairPitch",
                table: "FloorHoles",
                type: "float",
                nullable: false,
                defaultValue: 56.0);

            migrationBuilder.AddColumn<double>(
                name: "EndGOffset",
                table: "FloorBeams",
                type: "float",
                nullable: false,
                defaultValue: 55.0);

            migrationBuilder.AddColumn<bool>(
                name: "HasDroppedGExtraHole",
                table: "FloorBeams",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "IsDodaiShifted",
                table: "FloorBeams",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "RawInitialBeamCode",
                table: "FloorBeams",
                type: "nvarchar(max)",
                nullable: true,
                defaultValue: "");

            migrationBuilder.AddColumn<double>(
                name: "SectionWidth",
                table: "FloorBeams",
                type: "float",
                nullable: false,
                defaultValue: 100.0);

            migrationBuilder.AddColumn<double>(
                name: "StartGOffset",
                table: "FloorBeams",
                type: "float",
                nullable: false,
                defaultValue: 55.0);

            migrationBuilder.AddColumn<int>(
                name: "WidthType",
                table: "FloorBeams",
                type: "int",
                nullable: false,
                defaultValue: 100);

            migrationBuilder.AddColumn<double>(
                name: "Gap200",
                table: "CustomerParseSettings",
                type: "float",
                nullable: false,
                defaultValue: 5.0);

            migrationBuilder.CreateTable(
                name: "DodaiBeamCodes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ProjectId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BeamCode = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    SortNo = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DodaiBeamCodes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DodaiBeamCodes_Projects_ProjectId",
                        column: x => x.ProjectId,
                        principalTable: "Projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_DodaiBeamCodes_ProjectId_BeamCode",
                table: "DodaiBeamCodes",
                columns: new[] { "ProjectId", "BeamCode" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "DodaiBeamCodes");

            migrationBuilder.DropColumn(
                name: "NoDodaiBeamCode",
                table: "Projects");

            migrationBuilder.DropColumn(
                name: "BeamWidth",
                table: "Materials");

            migrationBuilder.DropColumn(
                name: "PairPitch",
                table: "FloorHoles");

            migrationBuilder.DropColumn(
                name: "EndGOffset",
                table: "FloorBeams");

            migrationBuilder.DropColumn(
                name: "HasDroppedGExtraHole",
                table: "FloorBeams");

            migrationBuilder.DropColumn(
                name: "IsDodaiShifted",
                table: "FloorBeams");

            migrationBuilder.DropColumn(
                name: "RawInitialBeamCode",
                table: "FloorBeams");

            migrationBuilder.DropColumn(
                name: "SectionWidth",
                table: "FloorBeams");

            migrationBuilder.DropColumn(
                name: "StartGOffset",
                table: "FloorBeams");

            migrationBuilder.DropColumn(
                name: "WidthType",
                table: "FloorBeams");

            migrationBuilder.DropColumn(
                name: "Gap200",
                table: "CustomerParseSettings");
        }
    }
}
