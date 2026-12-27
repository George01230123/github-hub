"""Read-only comparison of all original table values after an incremental upgrade."""
from pathlib import Path
import argparse
import sqlite3
import json
parser=argparse.ArgumentParser()
parser.add_argument("--source",type=Path,required=True)
parser.add_argument("--upgraded",type=Path,required=True)
parser.add_argument("--output",type=Path,required=True)
args=parser.parse_args()
def quote(name):return '"'+name.replace('"','""')+'"'
def connect(path):return sqlite3.connect(path.resolve().as_uri()+"?mode=ro",uri=True)
with connect(args.source) as old,connect(args.upgraded) as new:
    tables=[row[0] for row in old.execute("SELECT name FROM sqlite_master WHERE type='table'") if not row[0].startswith(("sqlite_","__EF"))]
    result={"migrationCount":new.execute("SELECT COUNT(*) FROM __EFMigrationsHistory").fetchone()[0],"businessTableCount":len([r for r in new.execute("SELECT name FROM sqlite_master WHERE type='table'") if not r[0].startswith(("sqlite_","__EF"))]),"integrity":new.execute("PRAGMA integrity_check").fetchone()[0],"foreignKeyViolations":list(new.execute("PRAGMA foreign_key_check")),"preservation":{}}
    for table in tables:
        columns=[r[1] for r in old.execute("PRAGMA table_info("+quote(table)+")")]
        sql="SELECT "+",".join(map(quote,columns))+" FROM "+quote(table)+" ORDER BY Id"
        before=list(old.execute(sql));after=list(new.execute(sql))
        result["preservation"][table]={"rowsBefore":len(before),"rowsAfter":len(after),"originalValuesPreserved":before==after}
    result["releaseNoticeCount"]=new.execute("SELECT COUNT(*) FROM ReleaseNotices").fetchone()[0]
    args.output.write_text(json.dumps(result,ensure_ascii=False,indent=2),encoding="utf-8")
    assert result["integrity"]=="ok" and not result["foreignKeyViolations"]
    assert all(v["originalValuesPreserved"] for v in result["preservation"].values())
    print("PASS: original values preserved; migrations",result["migrationCount"],"tables",result["businessTableCount"])
