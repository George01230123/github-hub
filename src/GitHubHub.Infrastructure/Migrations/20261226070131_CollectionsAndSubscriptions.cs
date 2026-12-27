using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GitHubHub.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class CollectionsAndSubscriptions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "IntervalHours",
                table: "Subscriptions",
                type: "INTEGER",
                nullable: false,
                defaultValue: 24);

            migrationBuilder.AddColumn<DateTime>(
                name: "LastAttemptAtUtc",
                table: "Subscriptions",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LastError",
                table: "Subscriptions",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "ScheduledChecks",
                table: "Subscriptions",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "ReleaseNotices",
                columns: table => new
                {
                    Id = table.Column<long>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    SubscriptionId = table.Column<long>(type: "INTEGER", nullable: false),
                    GitHubReleaseId = table.Column<long>(type: "INTEGER", nullable: false),
                    IsPrerelease = table.Column<bool>(type: "INTEGER", nullable: false),
                    TagName = table.Column<string>(type: "TEXT", nullable: false),
                    ReleaseUrl = table.Column<string>(type: "TEXT", nullable: false),
                    PublishedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: true),
                    ObservedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    IsBaseline = table.Column<bool>(type: "INTEGER", nullable: false),
                    IsRead = table.Column<bool>(type: "INTEGER", nullable: false),
                    IsIgnored = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReleaseNotices", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ReleaseNotices_Subscriptions_SubscriptionId",
                        column: x => x.SubscriptionId,
                        principalTable: "Subscriptions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ReleaseNotices_SubscriptionId_GitHubReleaseId_IsPrerelease",
                table: "ReleaseNotices",
                columns: new[] { "SubscriptionId", "GitHubReleaseId", "IsPrerelease" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ReleaseNotices");

            migrationBuilder.DropColumn(
                name: "IntervalHours",
                table: "Subscriptions");

            migrationBuilder.DropColumn(
                name: "LastAttemptAtUtc",
                table: "Subscriptions");

            migrationBuilder.DropColumn(
                name: "LastError",
                table: "Subscriptions");

            migrationBuilder.DropColumn(
                name: "ScheduledChecks",
                table: "Subscriptions");
        }
    }
}
