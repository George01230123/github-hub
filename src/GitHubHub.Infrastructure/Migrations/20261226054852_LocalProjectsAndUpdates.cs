using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GitHubHub.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class LocalProjectsAndUpdates : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Category",
                table: "LocalProjects",
                type: "TEXT",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<int>(
                name: "CheckIntervalHours",
                table: "LocalProjects",
                type: "INTEGER",
                nullable: false,
                defaultValue: 24);

            migrationBuilder.AddColumn<string>(
                name: "CommitSha",
                table: "LocalProjects",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ContentSha256",
                table: "LocalProjects",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DirectorySha256",
                table: "LocalProjects",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "DownloadTaskId",
                table: "LocalProjects",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "IgnoredTagsJson",
                table: "LocalProjects",
                type: "TEXT",
                nullable: false,
                defaultValue: "[]");

            migrationBuilder.AddColumn<bool>(
                name: "IsFavorite",
                table: "LocalProjects",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "Kind",
                table: "LocalProjects",
                type: "TEXT",
                nullable: false,
                defaultValue: "Imported");

            migrationBuilder.AddColumn<DateTime>(
                name: "LastCheckAttemptUtc",
                table: "LocalProjects",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "LastFetchedUtc",
                table: "LocalProjects",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LocalVersion",
                table: "LocalProjects",
                type: "TEXT",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "Notes",
                table: "LocalProjects",
                type: "TEXT",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "PackagePath",
                table: "LocalProjects",
                type: "TEXT",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RepositoryFullName",
                table: "LocalProjects",
                type: "TEXT",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<bool>(
                name: "ScheduledChecks",
                table: "LocalProjects",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "SourceUrl",
                table: "LocalProjects",
                type: "TEXT",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "State",
                table: "LocalProjects",
                type: "TEXT",
                nullable: false,
                defaultValue: "Active");

            migrationBuilder.AddColumn<string>(
                name: "TagsJson",
                table: "LocalProjects",
                type: "TEXT",
                nullable: false,
                defaultValue: "[]");

            migrationBuilder.AddColumn<string>(
                name: "VersionEvidence",
                table: "LocalProjects",
                type: "TEXT",
                nullable: false,
                defaultValue: "Unknown");

            migrationBuilder.CreateTable(
                name: "ProjectOperations",
                columns: table => new
                {
                    Id = table.Column<long>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    ParentOperationId = table.Column<long>(type: "INTEGER", nullable: true),
                    LocalProjectId = table.Column<long>(type: "INTEGER", nullable: true),
                    Kind = table.Column<string>(type: "TEXT", nullable: false),
                    Status = table.Column<string>(type: "TEXT", nullable: false),
                    ProjectName = table.Column<string>(type: "TEXT", nullable: false),
                    ProjectPath = table.Column<string>(type: "TEXT", nullable: false),
                    OldVersion = table.Column<string>(type: "TEXT", nullable: false),
                    NewVersion = table.Column<string>(type: "TEXT", nullable: false),
                    OldEvidence = table.Column<int>(type: "INTEGER", nullable: false),
                    OldDirectorySha256 = table.Column<string>(type: "TEXT", nullable: true),
                    OldContentSha256 = table.Column<string>(type: "TEXT", nullable: true),
                    OldPackagePath = table.Column<string>(type: "TEXT", nullable: true),
                    OldSourceUrl = table.Column<string>(type: "TEXT", nullable: true),
                    OldDownloadTaskId = table.Column<long>(type: "INTEGER", nullable: true),
                    OldCommit = table.Column<string>(type: "TEXT", nullable: true),
                    NewCommit = table.Column<string>(type: "TEXT", nullable: true),
                    BackupPath = table.Column<string>(type: "TEXT", nullable: true),
                    BackupSha256 = table.Column<string>(type: "TEXT", nullable: true),
                    ReleaseJson = table.Column<string>(type: "TEXT", nullable: true),
                    DownloadTaskId = table.Column<long>(type: "INTEGER", nullable: true),
                    InstallationId = table.Column<long>(type: "INTEGER", nullable: true),
                    ResultPath = table.Column<string>(type: "TEXT", nullable: true),
                    Detail = table.Column<string>(type: "TEXT", nullable: false),
                    StartedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    FinishedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProjectOperations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ProjectOperations_LocalProjects_LocalProjectId",
                        column: x => x.LocalProjectId,
                        principalTable: "LocalProjects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateIndex(
                name: "IX_LocalProjects_DownloadTaskId",
                table: "LocalProjects",
                column: "DownloadTaskId");

            migrationBuilder.CreateIndex(
                name: "IX_ProjectOperations_LocalProjectId",
                table: "ProjectOperations",
                column: "LocalProjectId");

            migrationBuilder.AddForeignKey(
                name: "FK_LocalProjects_DownloadTasks_DownloadTaskId",
                table: "LocalProjects",
                column: "DownloadTaskId",
                principalTable: "DownloadTasks",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_LocalProjects_DownloadTasks_DownloadTaskId",
                table: "LocalProjects");

            migrationBuilder.DropTable(
                name: "ProjectOperations");

            migrationBuilder.DropIndex(
                name: "IX_LocalProjects_DownloadTaskId",
                table: "LocalProjects");

            migrationBuilder.DropColumn(
                name: "Category",
                table: "LocalProjects");

            migrationBuilder.DropColumn(
                name: "CheckIntervalHours",
                table: "LocalProjects");

            migrationBuilder.DropColumn(
                name: "CommitSha",
                table: "LocalProjects");

            migrationBuilder.DropColumn(
                name: "ContentSha256",
                table: "LocalProjects");

            migrationBuilder.DropColumn(
                name: "DirectorySha256",
                table: "LocalProjects");

            migrationBuilder.DropColumn(
                name: "DownloadTaskId",
                table: "LocalProjects");

            migrationBuilder.DropColumn(
                name: "IgnoredTagsJson",
                table: "LocalProjects");

            migrationBuilder.DropColumn(
                name: "IsFavorite",
                table: "LocalProjects");

            migrationBuilder.DropColumn(
                name: "Kind",
                table: "LocalProjects");

            migrationBuilder.DropColumn(
                name: "LastCheckAttemptUtc",
                table: "LocalProjects");

            migrationBuilder.DropColumn(
                name: "LastFetchedUtc",
                table: "LocalProjects");

            migrationBuilder.DropColumn(
                name: "LocalVersion",
                table: "LocalProjects");

            migrationBuilder.DropColumn(
                name: "Notes",
                table: "LocalProjects");

            migrationBuilder.DropColumn(
                name: "PackagePath",
                table: "LocalProjects");

            migrationBuilder.DropColumn(
                name: "RepositoryFullName",
                table: "LocalProjects");

            migrationBuilder.DropColumn(
                name: "ScheduledChecks",
                table: "LocalProjects");

            migrationBuilder.DropColumn(
                name: "SourceUrl",
                table: "LocalProjects");

            migrationBuilder.DropColumn(
                name: "State",
                table: "LocalProjects");

            migrationBuilder.DropColumn(
                name: "TagsJson",
                table: "LocalProjects");

            migrationBuilder.DropColumn(
                name: "VersionEvidence",
                table: "LocalProjects");
        }
    }
}
