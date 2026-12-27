using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GitHubHub.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class DownloadQueueState : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Detail",
                table: "DownloadTasks",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "EntityTag",
                table: "DownloadTasks",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "FileName",
                table: "DownloadTasks",
                type: "TEXT",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<long>(
                name: "GitHubAssetId",
                table: "DownloadTasks",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<DateTime>(
                name: "LastModifiedUtc",
                table: "DownloadTasks",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "UpdatedAtUtc",
                table: "DownloadTasks",
                type: "TEXT",
                nullable: false,
                defaultValue: new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified));

            migrationBuilder.AddColumn<long>(
                name: "Bytes",
                table: "DownloadHistory",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<string>(
                name: "Error",
                table: "DownloadHistory",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "FileName",
                table: "DownloadHistory",
                type: "TEXT",
                nullable: false,
                defaultValue: "");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Detail",
                table: "DownloadTasks");

            migrationBuilder.DropColumn(
                name: "EntityTag",
                table: "DownloadTasks");

            migrationBuilder.DropColumn(
                name: "FileName",
                table: "DownloadTasks");

            migrationBuilder.DropColumn(
                name: "GitHubAssetId",
                table: "DownloadTasks");

            migrationBuilder.DropColumn(
                name: "LastModifiedUtc",
                table: "DownloadTasks");

            migrationBuilder.DropColumn(
                name: "UpdatedAtUtc",
                table: "DownloadTasks");

            migrationBuilder.DropColumn(
                name: "Bytes",
                table: "DownloadHistory");

            migrationBuilder.DropColumn(
                name: "Error",
                table: "DownloadHistory");

            migrationBuilder.DropColumn(
                name: "FileName",
                table: "DownloadHistory");
        }
    }
}
