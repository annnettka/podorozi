using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PoDorozi.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RideRequestsAndMapPoints : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<double>(
                name: "FromLatitude",
                table: "Trips",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "FromLongitude",
                table: "Trips",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "ToLatitude",
                table: "Trips",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "ToLongitude",
                table: "Trips",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CoordinateSource",
                table: "Locations",
                type: "character varying(250)",
                maxLength: 250,
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "Latitude",
                table: "Locations",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "Longitude",
                table: "Locations",
                type: "double precision",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "RideRequests",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PassengerId = table.Column<Guid>(type: "uuid", nullable: false),
                    FromLocationId = table.Column<Guid>(type: "uuid", nullable: false),
                    ToLocationId = table.Column<Guid>(type: "uuid", nullable: false),
                    FromLatitude = table.Column<double>(type: "double precision", nullable: false),
                    FromLongitude = table.Column<double>(type: "double precision", nullable: false),
                    ToLatitude = table.Column<double>(type: "double precision", nullable: false),
                    ToLongitude = table.Column<double>(type: "double precision", nullable: false),
                    DepartureAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Seats = table.Column<int>(type: "integer", nullable: false),
                    PricePerSeat = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                    Comment = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RideRequests", x => x.Id);
                    table.CheckConstraint("CK_RideRequests_Geo", "\"FromLatitude\" BETWEEN 49.55 AND 50.15 AND \"ToLatitude\" BETWEEN 49.55 AND 50.15 AND \"FromLongitude\" BETWEEN 23.55 AND 24.4 AND \"ToLongitude\" BETWEEN 23.55 AND 24.4");
                    table.CheckConstraint("CK_RideRequests_Price", "\"PricePerSeat\" BETWEEN 0 AND 5000");
                    table.CheckConstraint("CK_RideRequests_Route", "\"FromLocationId\" <> \"ToLocationId\"");
                    table.CheckConstraint("CK_RideRequests_Seats", "\"Seats\" BETWEEN 1 AND 8");
                    table.ForeignKey(
                        name: "FK_RideRequests_Locations_FromLocationId",
                        column: x => x.FromLocationId,
                        principalTable: "Locations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RideRequests_Locations_ToLocationId",
                        column: x => x.ToLocationId,
                        principalTable: "Locations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RideRequests_Users_PassengerId",
                        column: x => x.PassengerId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.UpdateData(
                table: "Locations",
                keyColumn: "Id",
                keyValue: new Guid("10000000-0000-0000-0000-000000000001"),
                columns: new[] { "CoordinateSource", "Latitude", "Longitude" },
                values: new object[] { "https://www.openstreetmap.org/relation/2166192", 49.841931600000002, 24.032373100000001 });

            migrationBuilder.UpdateData(
                table: "Locations",
                keyColumn: "Id",
                keyValue: new Guid("10000000-0000-0000-0000-000000000002"),
                columns: new[] { "CoordinateSource", "Latitude", "Longitude" },
                values: new object[] { "https://www.openstreetmap.org/node/1831445863", 49.794117, 24.057585 });

            migrationBuilder.UpdateData(
                table: "Locations",
                keyColumn: "Id",
                keyValue: new Guid("10000000-0000-0000-0000-000000000003"),
                columns: new[] { "CoordinateSource", "Latitude", "Longitude" },
                values: new object[] { "https://www.openstreetmap.org/relation/2126586", 49.810423700000001, 24.001237199999998 });

            migrationBuilder.UpdateData(
                table: "Locations",
                keyColumn: "Id",
                keyValue: new Guid("10000000-0000-0000-0000-000000000004"),
                columns: new[] { "CoordinateSource", "Latitude", "Longitude" },
                values: new object[] { "https://www.openstreetmap.org/node/9543603568", 49.8399112, 23.9938644 });

            migrationBuilder.UpdateData(
                table: "Locations",
                keyColumn: "Id",
                keyValue: new Guid("10000000-0000-0000-0000-000000000005"),
                columns: new[] { "CoordinateSource", "Latitude", "Longitude" },
                values: new object[] { "https://www.openstreetmap.org/node/1831906069", 49.846227499999998, 23.978914199999998 });

            migrationBuilder.UpdateData(
                table: "Locations",
                keyColumn: "Id",
                keyValue: new Guid("10000000-0000-0000-0000-000000000006"),
                columns: new[] { "CoordinateSource", "Latitude", "Longitude" },
                values: new object[] { "https://www.openstreetmap.org/node/1831923906", 49.874485999999997, 23.9485809 });

            migrationBuilder.UpdateData(
                table: "Locations",
                keyColumn: "Id",
                keyValue: new Guid("10000000-0000-0000-0000-000000000007"),
                columns: new[] { "CoordinateSource", "Latitude", "Longitude" },
                values: new object[] { "https://www.openstreetmap.org/node/1831917245", 49.855029500000001, 24.033418600000001 });

            migrationBuilder.UpdateData(
                table: "Locations",
                keyColumn: "Id",
                keyValue: new Guid("10000000-0000-0000-0000-000000000008"),
                columns: new[] { "CoordinateSource", "Latitude", "Longitude" },
                values: new object[] { "https://www.openstreetmap.org/way/147598593", 49.8029461, 24.008655399999999 });

            migrationBuilder.UpdateData(
                table: "Locations",
                keyColumn: "Id",
                keyValue: new Guid("10000000-0000-0000-0000-000000000009"),
                columns: new[] { "CoordinateSource", "Latitude", "Longitude" },
                values: new object[] { "https://www.openstreetmap.org/relation/2108756", 49.816801300000002, 24.1381342 });

            migrationBuilder.UpdateData(
                table: "Locations",
                keyColumn: "Id",
                keyValue: new Guid("10000000-0000-0000-0000-000000000010"),
                columns: new[] { "CoordinateSource", "Latitude", "Longitude" },
                values: new object[] { "https://www.openstreetmap.org/relation/2108755", 49.902534299999999, 23.9466945 });

            migrationBuilder.UpdateData(
                table: "Locations",
                keyColumn: "Id",
                keyValue: new Guid("10000000-0000-0000-0000-000000000011"),
                columns: new[] { "CoordinateSource", "Latitude", "Longitude" },
                values: new object[] { "https://www.openstreetmap.org/relation/2814325", 49.835937999999999, 23.880661700000001 });

            migrationBuilder.UpdateData(
                table: "Locations",
                keyColumn: "Id",
                keyValue: new Guid("10000000-0000-0000-0000-000000000012"),
                columns: new[] { "CoordinateSource", "Latitude", "Longitude" },
                values: new object[] { "https://www.openstreetmap.org/relation/3382029", 49.779767800000002, 23.9791691 });

            migrationBuilder.UpdateData(
                table: "Locations",
                keyColumn: "Id",
                keyValue: new Guid("10000000-0000-0000-0000-000000000013"),
                columns: new[] { "CoordinateSource", "Latitude", "Longitude" },
                values: new object[] { "https://www.openstreetmap.org/relation/3936489", 49.824806000000002, 23.886192000000001 });

            migrationBuilder.UpdateData(
                table: "Locations",
                keyColumn: "Id",
                keyValue: new Guid("10000000-0000-0000-0000-000000000014"),
                columns: new[] { "CoordinateSource", "Latitude", "Longitude" },
                values: new object[] { "https://www.openstreetmap.org/relation/4615760", 49.902675100000003, 24.0876223 });

            migrationBuilder.UpdateData(
                table: "Locations",
                keyColumn: "Id",
                keyValue: new Guid("10000000-0000-0000-0000-000000000015"),
                columns: new[] { "CoordinateSource", "Latitude", "Longitude" },
                values: new object[] { "https://www.openstreetmap.org/relation/8014864", 49.784596000000001, 23.646562599999999 });

            migrationBuilder.UpdateData(
                table: "Locations",
                keyColumn: "Id",
                keyValue: new Guid("10000000-0000-0000-0000-000000000016"),
                columns: new[] { "CoordinateSource", "Latitude", "Longitude" },
                values: new object[] { "https://www.openstreetmap.org/relation/7992879", 50.056134, 23.9711967 });

            migrationBuilder.UpdateData(
                table: "Locations",
                keyColumn: "Id",
                keyValue: new Guid("10000000-0000-0000-0000-000000000017"),
                columns: new[] { "CoordinateSource", "Latitude", "Longitude" },
                values: new object[] { "https://www.openstreetmap.org/relation/4238150", 49.718958200000003, 23.904728800000001 });

            migrationBuilder.CreateIndex(
                name: "IX_RideRequests_FromLocationId_ToLocationId_DepartureAt",
                table: "RideRequests",
                columns: new[] { "FromLocationId", "ToLocationId", "DepartureAt" });

            migrationBuilder.CreateIndex(
                name: "IX_RideRequests_PassengerId_DepartureAt",
                table: "RideRequests",
                columns: new[] { "PassengerId", "DepartureAt" });

            migrationBuilder.CreateIndex(
                name: "IX_RideRequests_Status_DepartureAt",
                table: "RideRequests",
                columns: new[] { "Status", "DepartureAt" });

            migrationBuilder.CreateIndex(
                name: "IX_RideRequests_ToLocationId",
                table: "RideRequests",
                column: "ToLocationId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "RideRequests");

            migrationBuilder.DropColumn(
                name: "FromLatitude",
                table: "Trips");

            migrationBuilder.DropColumn(
                name: "FromLongitude",
                table: "Trips");

            migrationBuilder.DropColumn(
                name: "ToLatitude",
                table: "Trips");

            migrationBuilder.DropColumn(
                name: "ToLongitude",
                table: "Trips");

            migrationBuilder.DropColumn(
                name: "CoordinateSource",
                table: "Locations");

            migrationBuilder.DropColumn(
                name: "Latitude",
                table: "Locations");

            migrationBuilder.DropColumn(
                name: "Longitude",
                table: "Locations");
        }
    }
}
