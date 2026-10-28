using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PoDorozi.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RequestOfferConversations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<Guid>(
                name: "TripId",
                table: "Conversations",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AddColumn<Guid>(
                name: "DriverId",
                table: "Conversations",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RequestOfferStatus",
                table: "Conversations",
                type: "character varying(16)",
                maxLength: 16,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "RideRequestId",
                table: "Conversations",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Conversations_DriverId",
                table: "Conversations",
                column: "DriverId");

            migrationBuilder.CreateIndex(
                name: "IX_Conversations_RideRequestId_DriverId",
                table: "Conversations",
                columns: new[] { "RideRequestId", "DriverId" },
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_Conversations_Context",
                table: "Conversations",
                sql: "(\"TripId\" IS NOT NULL AND \"RideRequestId\" IS NULL AND \"DriverId\" IS NULL AND \"RequestOfferStatus\" IS NULL) OR (\"TripId\" IS NULL AND \"RideRequestId\" IS NOT NULL AND \"DriverId\" IS NOT NULL AND \"DriverId\" <> \"PassengerId\" AND \"RequestOfferStatus\" IS NOT NULL AND \"RequestOfferStatus\" IN ('Draft','Pending','Accepted','Rejected'))");

            migrationBuilder.AddForeignKey(
                name: "FK_Conversations_RideRequests_RideRequestId",
                table: "Conversations",
                column: "RideRequestId",
                principalTable: "RideRequests",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Conversations_Users_DriverId",
                table: "Conversations",
                column: "DriverId",
                principalTable: "Users",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Do not destroy private request conversations or replace their context with an invalid trip.
            migrationBuilder.Sql("""
                DO $guard$ BEGIN
                    IF EXISTS (SELECT 1 FROM "Conversations" WHERE "RideRequestId" IS NOT NULL) THEN
                        RAISE EXCEPTION 'Rollback blocked: request conversations exist. Keep the forward schema and use a compatible application release.';
                    END IF;
                END $guard$;
                """);
            migrationBuilder.DropForeignKey(
                name: "FK_Conversations_RideRequests_RideRequestId",
                table: "Conversations");

            migrationBuilder.DropForeignKey(
                name: "FK_Conversations_Users_DriverId",
                table: "Conversations");

            migrationBuilder.DropIndex(
                name: "IX_Conversations_DriverId",
                table: "Conversations");

            migrationBuilder.DropIndex(
                name: "IX_Conversations_RideRequestId_DriverId",
                table: "Conversations");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Conversations_Context",
                table: "Conversations");

            migrationBuilder.DropColumn(
                name: "DriverId",
                table: "Conversations");

            migrationBuilder.DropColumn(
                name: "RequestOfferStatus",
                table: "Conversations");

            migrationBuilder.DropColumn(
                name: "RideRequestId",
                table: "Conversations");

            migrationBuilder.AlterColumn<Guid>(
                name: "TripId",
                table: "Conversations",
                type: "uuid",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);
        }
    }
}
