"""Read the isolated verification database; never changes user data."""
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
        "tables": [x[0] for x in db.execute("SELECT name FROM sqlite_master WHERE type='table' ORDER BY name")
                   if not x[0].startswith(("sqlite_", "__EF"))],
        "tasks": [dict(x) for x in db.execute("SELECT Id,Kind,FileName,Status,DownloadedBytes,Sha256,Verification,Attempts FROM DownloadTasks")],
        "historyCount": db.execute("SELECT COUNT(*) FROM DownloadHistory").fetchone()[0],
        "favorites": db.execute("SELECT COUNT(*) FROM Favorites").fetchone()[0],
        "searchHistory": db.execute("SELECT COUNT(*) FROM SearchHistory").fetchone()[0],
    }
(root / "artifacts/stage3-database-result.json").write_text(json.dumps(result, ensure_ascii=False, indent=2), encoding="utf-8")
print("Integrity:", result["integrity"], "| Business tables:", len(result["tables"]), "| Migrations:", len(result["migrations"]))
