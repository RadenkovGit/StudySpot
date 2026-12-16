using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace StudySpot.Migrations
{
    /// <inheritdoc />
    public partial class AddStudyGoals : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "StudyGoals",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    UserId = table.Column<string>(type: "nvarchar(450)", nullable: false),
                    WeekStartDate = table.Column<DateOnly>(type: "date", nullable: false),
                    TargetMinutes = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StudyGoals", x => x.Id);
                    table.CheckConstraint("CK_StudyGoals_TargetMinutes", "[TargetMinutes] BETWEEN 5 AND 10080");
                    table.CheckConstraint("CK_StudyGoals_WeekStartDate", "DATEDIFF(day, '19000101', [WeekStartDate]) % 7 = 0");
                    table.ForeignKey(
                        name: "FK_StudyGoals_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_StudyGoals_UserId_WeekStartDate",
                table: "StudyGoals",
                columns: new[] { "UserId", "WeekStartDate" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "StudyGoals");
        }
    }
}
