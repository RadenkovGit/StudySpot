using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace StudySpot.Migrations
{
    /// <inheritdoc />
    public partial class AddOwnershipAndVisibility : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_StudySessions_StudyPlaces_StudyPlaceId",
                table: "StudySessions");

            migrationBuilder.AddColumn<string>(
                name: "OwnerId",
                table: "StudySessions",
                type: "nvarchar(450)",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsPublic",
                table: "StudyPlaces",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "OwnerId",
                table: "StudyPlaces",
                type: "nvarchar(450)",
                nullable: true);

            // Only untouched sample places become public. Every other existing record may be personal,
            // even under a sample id, so it stays private and without an owner.
            // EXEC lets a generated SQL script use the column it has just added.
            migrationBuilder.Sql(@"EXEC(N'
                UPDATE p
                SET p.IsPublic = 1
                FROM StudyPlaces AS p
                JOIN (VALUES
                    (1, N''City Library Reading Room'', N''Central Square, second floor'', N''Quiet at all times. Lockers at the entrance.'', 1, 1, 1),
                    (2, N''Corner Cafe'', N''Park Street 12'', N''Good for short sessions. Gets loud around noon.'', 1, 0, 2),
                    (3, N''Faculty Study Hall'', N''Main campus, building B, room 204'', N'''', 1, 1, 3),
                    (4, N''Desk at Home'', N''Home office'', N''Best for evening sessions.'', 1, 1, 4)
                ) AS s (Id, Name, Location, Notes, HasWifi, HasPowerOutlets, PlaceTypeId)
                    ON p.Id = s.Id
                    AND p.Name = s.Name COLLATE Latin1_General_BIN2
                    AND p.Location = s.Location COLLATE Latin1_General_BIN2
                    AND ISNULL(p.Notes, N'''') = s.Notes COLLATE Latin1_General_BIN2
                    AND p.HasWifi = s.HasWifi
                    AND p.HasPowerOutlets = s.HasPowerOutlets
                    AND p.PlaceTypeId = s.PlaceTypeId
                WHERE NOT EXISTS (SELECT 1 FROM StudySessions AS ss WHERE ss.StudyPlaceId = p.Id)')");

            migrationBuilder.CreateIndex(
                name: "IX_StudySessions_OwnerId",
                table: "StudySessions",
                column: "OwnerId");

            migrationBuilder.CreateIndex(
                name: "IX_StudyPlaces_OwnerId",
                table: "StudyPlaces",
                column: "OwnerId");

            migrationBuilder.AddForeignKey(
                name: "FK_StudyPlaces_AspNetUsers_OwnerId",
                table: "StudyPlaces",
                column: "OwnerId",
                principalTable: "AspNetUsers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_StudySessions_AspNetUsers_OwnerId",
                table: "StudySessions",
                column: "OwnerId",
                principalTable: "AspNetUsers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_StudySessions_StudyPlaces_StudyPlaceId",
                table: "StudySessions",
                column: "StudyPlaceId",
                principalTable: "StudyPlaces",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_StudyPlaces_AspNetUsers_OwnerId",
                table: "StudyPlaces");

            migrationBuilder.DropForeignKey(
                name: "FK_StudySessions_AspNetUsers_OwnerId",
                table: "StudySessions");

            migrationBuilder.DropForeignKey(
                name: "FK_StudySessions_StudyPlaces_StudyPlaceId",
                table: "StudySessions");

            migrationBuilder.DropIndex(
                name: "IX_StudySessions_OwnerId",
                table: "StudySessions");

            migrationBuilder.DropIndex(
                name: "IX_StudyPlaces_OwnerId",
                table: "StudyPlaces");

            migrationBuilder.DropColumn(
                name: "OwnerId",
                table: "StudySessions");

            migrationBuilder.DropColumn(
                name: "IsPublic",
                table: "StudyPlaces");

            migrationBuilder.DropColumn(
                name: "OwnerId",
                table: "StudyPlaces");

            migrationBuilder.AddForeignKey(
                name: "FK_StudySessions_StudyPlaces_StudyPlaceId",
                table: "StudySessions",
                column: "StudyPlaceId",
                principalTable: "StudyPlaces",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }
    }
}
