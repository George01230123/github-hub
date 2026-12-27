using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GitHubHub.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class CompleteDownloadEngine : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "Attempts",
                table: "DownloadTasks",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "CloneDepth",
                table: "DownloadTasks",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "ExpectedCommit",
                table: "DownloadTasks",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ExpectedSha256",
                table: "DownloadTasks",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "HashSource",
                table: "DownloadTasks",
                type: "TEXT",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Kind",
                table: "DownloadTasks",
                type: "TEXT",
                nullable: false,
                defaultValue: "ReleaseAsset");

            migrationBuilder.AddColumn<int>(
                name: "Priority",
                table: "DownloadTasks",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "ProcessLogPath",
                table: "DownloadTasks",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Reference",
                table: "DownloadTasks",
                type: "TEXT",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "RequestUrl",
                table: "DownloadTasks",
                type: "TEXT",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Sha256",
                table: "DownloadTasks",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SourceKey",
                table: "DownloadTasks",
                type: "TEXT",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Verification",
                table: "DownloadTasks",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Attempts",
                table: "DownloadHistory",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "CloneDepth",
                table: "DownloadHistory",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "ExpectedCommit",
                table: "DownloadHistory",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ExpectedSha256",
                table: "DownloadHistory",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "HashSource",
                table: "DownloadHistory",
                type: "TEXT",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Kind",
                table: "DownloadHistory",
                type: "TEXT",
                nullable: false,
                defaultValue: "ReleaseAsset");

            migrationBuilder.AddColumn<string>(
                name: "Outcome",
                table: "DownloadHistory",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Priority",
                table: "DownloadHistory",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "ProcessLogPath",
                table: "DownloadHistory",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Reference",
                table: "DownloadHistory",
                type: "TEXT",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "RequestUrl",
                table: "DownloadHistory",
                type: "TEXT",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Sha256",
                table: "DownloadHistory",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SourceKey",
                table: "DownloadHistory",
                type: "TEXT",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Verification",
                table: "DownloadHistory",
                type: "TEXT",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_DownloadTasks_SourceKey_TargetPath",
                table: "DownloadTasks",
                columns: new[] { "SourceKey", "TargetPath" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_DownloadTasks_SourceKey_TargetPath",
                table: "DownloadTasks");

            migrationBuilder.DropColumn(
                name: "Attempts",
                table: "DownloadTasks");

            migrationBuilder.DropColumn(
                name: "CloneDepth",
                table: "DownloadTasks");

            migrationBuilder.DropColumn(
                name: "ExpectedCommit",
                table: "DownloadTasks");

            migrationBuilder.DropColumn(
                name: "ExpectedSha256",
                table: "DownloadTasks");

            migrationBuilder.DropColumn(
                name: "HashSource",
                table: "DownloadTasks");

            migrationBuilder.DropColumn(
                name: "Kind",
                table: "DownloadTasks");

            migrationBuilder.DropColumn(
                name: "Priority",
                table: "DownloadTasks");

            migrationBuilder.DropColumn(
                name: "ProcessLogPath",
                table: "DownloadTasks");

            migrationBuilder.DropColumn(
                name: "Reference",
                table: "DownloadTasks");

            migrationBuilder.DropColumn(
                name: "RequestUrl",
                table: "DownloadTasks");

            migrationBuilder.DropColumn(
                name: "Sha256",
                table: "DownloadTasks");

            migrationBuilder.DropColumn(
                name: "SourceKey",
                table: "DownloadTasks");

            migrationBuilder.DropColumn(
                name: "Verification",
                table: "DownloadTasks");

            migrationBuilder.DropColumn(
                name: "Attempts",
                table: "DownloadHistory");

            migrationBuilder.DropColumn(
                name: "CloneDepth",
                table: "DownloadHistory");

            migrationBuilder.DropColumn(
                name: "ExpectedCommit",
                table: "DownloadHistory");

            migrationBuilder.DropColumn(
                name: "ExpectedSha256",
                table: "DownloadHistory");

            migrationBuilder.DropColumn(
                name: "HashSource",
                table: "DownloadHistory");

            migrationBuilder.DropColumn(
                name: "Kind",
                table: "DownloadHistory");

            migrationBuilder.DropColumn(
                name: "Outcome",
                table: "DownloadHistory");

            migrationBuilder.DropColumn(
                name: "Priority",
                table: "DownloadHistory");

            migrationBuilder.DropColumn(
                name: "ProcessLogPath",
                table: "DownloadHistory");

            migrationBuilder.DropColumn(
                name: "Reference",
                table: "DownloadHistory");

            migrationBuilder.DropColumn(
                name: "RequestUrl",
                table: "DownloadHistory");

            migrationBuilder.DropColumn(
                name: "Sha256",
                table: "DownloadHistory");

            migrationBuilder.DropColumn(
                name: "SourceKey",
                table: "DownloadHistory");

            migrationBuilder.DropColumn(
                name: "Verification",
                table: "DownloadHistory");
        }
    }
}
