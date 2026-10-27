using System;
using Microsoft.EntityFrameworkCore.Migrations;
using NpgsqlTypes;

#nullable disable

namespace PoDorozi.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RoadRoutesAndActiveTrips : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "PreferredNavigation",
                table: "Users",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "GoogleMaps");

            migrationBuilder.AddColumn<bool>(
                name: "AllowJoiningInProgress",
                table: "Trips",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "EndedAt",
                table: "Trips",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "LocationSharingEnabled",
                table: "Trips",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<Guid>(
                name: "RoutePlanId",
                table: "Trips",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "StartedAt",
                table: "Trips",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DedupKey",
                table: "Notifications",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "ApproachAlerts",
                table: "Bookings",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<double>(
                name: "DetourSeconds",
                table: "Bookings",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "DropoffLatitude",
                table: "Bookings",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "DropoffLongitude",
                table: "Bookings",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "DropoffProgressMeters",
                table: "Bookings",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "PickupLatitude",
                table: "Bookings",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "PickupLongitude",
                table: "Bookings",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<double>(
                name: "PickupProgressMeters",
                table: "Bookings",
                type: "double precision",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PickupState",
                table: "Bookings",
                type: "character varying(16)",
                maxLength: 16,
                nullable: false,
                defaultValue: "Waiting");

            migrationBuilder.CreateTable(
                name: "RoutePlans",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    OwnerId = table.Column<Guid>(type: "uuid", nullable: false),
                    Provider = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    GeometryJson = table.Column<string>(type: "jsonb", nullable: false),
                    DistanceMeters = table.Column<double>(type: "double precision", nullable: false),
                    DurationSeconds = table.Column<double>(type: "double precision", nullable: false),
                    MaxDetourMinutes = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ExpiresAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RoutePlans", x => x.Id);
                    table.CheckConstraint("CK_RoutePlans_Estimates", "\"DistanceMeters\" > 0 AND \"DurationSeconds\" > 0 AND \"MaxDetourMinutes\" BETWEEN 0 AND 30");
                    table.ForeignKey(
                        name: "FK_RoutePlans_Users_OwnerId",
                        column: x => x.OwnerId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "TripPositions",
                columns: table => new
                {
                    TripId = table.Column<Guid>(type: "uuid", nullable: false),
                    Latitude = table.Column<double>(type: "double precision", nullable: false),
                    Longitude = table.Column<double>(type: "double precision", nullable: false),
                    AccuracyMeters = table.Column<double>(type: "double precision", nullable: false),
                    ProgressMeters = table.Column<double>(type: "double precision", nullable: false),
                    OnRoute = table.Column<bool>(type: "boolean", nullable: false),
                    RecordedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ReceivedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TripPositions", x => x.TripId);
                    table.ForeignKey(
                        name: "FK_TripPositions_Trips_TripId",
                        column: x => x.TripId,
                        principalTable: "Trips",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "RouteSegments",
                columns: table => new
                {
                    RoutePlanId = table.Column<Guid>(type: "uuid", nullable: false),
                    Order = table.Column<int>(type: "integer", nullable: false),
                    MinLatitude = table.Column<double>(type: "double precision", nullable: false),
                    MaxLatitude = table.Column<double>(type: "double precision", nullable: false),
                    MinLongitude = table.Column<double>(type: "double precision", nullable: false),
                    MaxLongitude = table.Column<double>(type: "double precision", nullable: false),
                    Bounds = table.Column<NpgsqlBox>(type: "box", nullable: false, computedColumnSql: "box(point(\"MinLongitude\", \"MinLatitude\"), point(\"MaxLongitude\", \"MaxLatitude\"))", stored: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RouteSegments", x => new { x.RoutePlanId, x.Order });
                    table.ForeignKey(
                        name: "FK_RouteSegments_RoutePlans_RoutePlanId",
                        column: x => x.RoutePlanId,
                        principalTable: "RoutePlans",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "RouteWaypoint",
                columns: table => new
                {
                    RoutePlanId = table.Column<Guid>(type: "uuid", nullable: false),
                    Order = table.Column<int>(type: "integer", nullable: false),
                    Label = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    Latitude = table.Column<double>(type: "double precision", nullable: false),
                    Longitude = table.Column<double>(type: "double precision", nullable: false),
                    LegSeconds = table.Column<double>(type: "double precision", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RouteWaypoint", x => new { x.RoutePlanId, x.Order });
                    table.ForeignKey(
                        name: "FK_RouteWaypoint_RoutePlans_RoutePlanId",
                        column: x => x.RoutePlanId,
                        principalTable: "RoutePlans",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Trips_RoutePlanId",
                table: "Trips",
                column: "RoutePlanId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Notifications_UserId_DedupKey",
                table: "Notifications",
                columns: new[] { "UserId", "DedupKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RoutePlans_ExpiresAt",
                table: "RoutePlans",
                column: "ExpiresAt");

            migrationBuilder.CreateIndex(
                name: "IX_RoutePlans_OwnerId",
                table: "RoutePlans",
                column: "OwnerId");

            migrationBuilder.CreateIndex(
                name: "IX_RouteSegments_Bounds",
                table: "RouteSegments",
                column: "Bounds")
                .Annotation("Npgsql:IndexMethod", "gist");

            migrationBuilder.CreateIndex(
                name: "IX_TripPositions_ReceivedAt",
                table: "TripPositions",
                column: "ReceivedAt");

            migrationBuilder.AddForeignKey(
                name: "FK_Trips_RoutePlans_RoutePlanId",
                table: "Trips",
                column: "RoutePlanId",
                principalTable: "RoutePlans",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Trips_RoutePlans_RoutePlanId",
                table: "Trips");

            migrationBuilder.DropTable(
                name: "RouteSegments");

            migrationBuilder.DropTable(
                name: "RouteWaypoint");

            migrationBuilder.DropTable(
                name: "TripPositions");

            migrationBuilder.DropTable(
                name: "RoutePlans");

            migrationBuilder.DropIndex(
                name: "IX_Trips_RoutePlanId",
                table: "Trips");

            migrationBuilder.DropIndex(
                name: "IX_Notifications_UserId_DedupKey",
                table: "Notifications");

            migrationBuilder.DropColumn(
                name: "PreferredNavigation",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "AllowJoiningInProgress",
                table: "Trips");

            migrationBuilder.DropColumn(
                name: "EndedAt",
                table: "Trips");

            migrationBuilder.DropColumn(
                name: "LocationSharingEnabled",
                table: "Trips");

            migrationBuilder.DropColumn(
                name: "RoutePlanId",
                table: "Trips");

            migrationBuilder.DropColumn(
                name: "StartedAt",
                table: "Trips");

            migrationBuilder.DropColumn(
                name: "DedupKey",
                table: "Notifications");

            migrationBuilder.DropColumn(
                name: "ApproachAlerts",
                table: "Bookings");

            migrationBuilder.DropColumn(
                name: "DetourSeconds",
                table: "Bookings");

            migrationBuilder.DropColumn(
                name: "DropoffLatitude",
                table: "Bookings");

            migrationBuilder.DropColumn(
                name: "DropoffLongitude",
                table: "Bookings");

            migrationBuilder.DropColumn(
                name: "DropoffProgressMeters",
                table: "Bookings");

            migrationBuilder.DropColumn(
                name: "PickupLatitude",
                table: "Bookings");

            migrationBuilder.DropColumn(
                name: "PickupLongitude",
                table: "Bookings");

            migrationBuilder.DropColumn(
                name: "PickupProgressMeters",
                table: "Bookings");

            migrationBuilder.DropColumn(
                name: "PickupState",
                table: "Bookings");
        }
    }
}
