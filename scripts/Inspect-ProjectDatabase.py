"""Read the isolated verification DB; never changes installed software or user data."""
import json
import pathlib
import sqlite3

root = pathlib.Path(__file__).resolve().parent.parent
database = root / "artifacts/runtime-data/hub.db"
with sqlite3.connect(f"file:{database.as_posix()}?mode=ro", uri=True) as db:
    db.row_factory = sqlite3.Row
    result = {
        "database": str(database),
        "integrity": db.execute("PRAGMA integrity_check").fetchone()[0],
        "foreignKeyViolations": [list(x) for x in db.execute("PRAGMA foreign_key_check")],
        "migrations": [x[0] for x in db.execute("SELECT MigrationId FROM __EFMigrationsHistory")],
        "businessTables": [x[0] for x in db.execute("SELECT name FROM sqlite_master WHERE type='table' ORDER BY name")
                           if not x[0].startswith(("sqlite_", "__EF"))],
        "downloadTasks": [dict(x) for x in db.execute("SELECT Id,Kind,FileName,Status,DownloadedBytes FROM DownloadTasks")],
        "downloadHistoryCount": db.execute("SELECT COUNT(*) FROM DownloadHistory").fetchone()[0],
        "installations": [dict(x) for x in db.execute("SELECT Id,Name,Kind,Status,LocalProjectId FROM Installations")],
        "localProjects": [dict(x) for x in db.execute("SELECT Id,Name,Kind,LocalVersion,VersionEvidence,LocalPath FROM LocalProjects")],
        "operations": [dict(x) for x in db.execute("SELECT Id,Kind,Status,OldVersion,NewVersion,Detail FROM ProjectOperations")],
        "projectVersionCount": db.execute("SELECT COUNT(*) FROM ProjectVersions").fetchone()[0],
    }
(root / "artifacts/stage5-database-result.json").write_text(json.dumps(result, ensure_ascii=False, indent=2), encoding="utf-8")
print("Integrity:", result["integrity"], "| Tables:", len(result["businessTables"]), "| Migrations:", len(result["migrations"]))
print("Preserved downloads:", len(result["downloadTasks"]), "| Preserved download history:", result["downloadHistoryCount"])
print("Actual verification UI installations:", len(result["installations"]), "(no demo records injected)")
