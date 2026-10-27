using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PoDorozi.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AccountDeletionLifecycle : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "DeletionRequestedAt",
                table: "Users",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsDeleted",
                table: "Users",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AlterColumn<Guid>(
                name: "UserId",
                table: "AccountDeletionRequests",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AddColumn<int>(
                name: "Attempts",
                table: "AccountDeletionRequests",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ConfirmedAt",
                table: "AccountDeletionRequests",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "DueAt",
                table: "AccountDeletionRequests",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "FinishedAt",
                table: "AccountDeletionRequests",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "LastAttemptAt",
                table: "AccountDeletionRequests",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LastError",
                table: "AccountDeletionRequests",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PolicyVersion",
                table: "AccountDeletionRequests",
                type: "character varying(24)",
                maxLength: 24,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ProcessAfter",
                table: "AccountDeletionRequests",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ReceiptExpiresAt",
                table: "AccountDeletionRequests",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ReceiptHash",
                table: "AccountDeletionRequests",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Status",
                table: "AccountDeletionRequests",
                type: "character varying(24)",
                maxLength: 24,
                nullable: false,
                defaultValue: "AwaitingConfirmation");

            migrationBuilder.CreateIndex(
                name: "IX_AccountDeletionRequests_ReceiptHash",
                table: "AccountDeletionRequests",
                column: "ReceiptHash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AccountDeletionRequests_Status_ProcessAfter",
                table: "AccountDeletionRequests",
                columns: new[] { "Status", "ProcessAfter" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_AccountDeletionRequests_ReceiptHash",
                table: "AccountDeletionRequests");

            migrationBuilder.DropIndex(
                name: "IX_AccountDeletionRequests_Status_ProcessAfter",
                table: "AccountDeletionRequests");

            migrationBuilder.DropColumn(
                name: "DeletionRequestedAt",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "IsDeleted",
                table: "Users");

            migrationBuilder.DropColumn(
                name: "Attempts",
                table: "AccountDeletionRequests");

            migrationBuilder.DropColumn(
                name: "ConfirmedAt",
                table: "AccountDeletionRequests");

            migrationBuilder.DropColumn(
                name: "DueAt",
                table: "AccountDeletionRequests");

            migrationBuilder.DropColumn(
                name: "FinishedAt",
                table: "AccountDeletionRequests");

            migrationBuilder.DropColumn(
                name: "LastAttemptAt",
                table: "AccountDeletionRequests");

            migrationBuilder.DropColumn(
                name: "LastError",
                table: "AccountDeletionRequests");

            migrationBuilder.DropColumn(
                name: "PolicyVersion",
                table: "AccountDeletionRequests");

            migrationBuilder.DropColumn(
                name: "ProcessAfter",
                table: "AccountDeletionRequests");

            migrationBuilder.DropColumn(
                name: "ReceiptExpiresAt",
                table: "AccountDeletionRequests");

            migrationBuilder.DropColumn(
                name: "ReceiptHash",
                table: "AccountDeletionRequests");

            migrationBuilder.DropColumn(
                name: "Status",
                table: "AccountDeletionRequests");

            migrationBuilder.AlterColumn<Guid>(
                name: "UserId",
                table: "AccountDeletionRequests",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);
        }
    }
}
