"""Package the screenshot acceptance revision. Allowlist source/evidence, never user databases."""
from pathlib import Path
import argparse,zipfile,hashlib,json,xml.etree.ElementTree as ET
parser=argparse.ArgumentParser()
parser.add_argument("--output",type=Path,required=True)
args=parser.parse_args()
root=Path(__file__).resolve().parent.parent
out=args.output.resolve();out.mkdir(parents=True,exist_ok=True)
excluded={"bin","obj",".git",".vs","__pycache__"}
source=[]
for folder in ("src","tests","docs","scripts"):
 source.extend(f for f in (root/folder).rglob("*") if f.is_file() and not any(p in excluded for p in f.relative_to(root).parts))
source.extend(f for f in root.iterdir() if f.is_file() and (f.name==".gitignore" or f.suffix in {".sln",".slnx",".json",".md",".props",".targets"}))
if (root/".config").exists():source.extend((root/".config").rglob("*.json"))
source.extend(f for f in (root/"artifacts").glob("acceptance-*") if f.is_file() and f.suffix in {".log",".json",".wxs"})
source.extend((root/"artifacts/test-results").glob("acceptance-*.trx"))
archives=[]
filename=out/"GitHubHub-0.10.0-Source.zip"
with zipfile.ZipFile(filename,"w",zipfile.ZIP_DEFLATED) as z:
 for f in sorted(set(source)):z.write(f,"GitHubHub/"+f.relative_to(root).as_posix())
archives.append(filename)
published=root/"artifacts/publish-acceptance"
if not (published/"coreclr.dll").exists():raise SystemExit("Self-contained publication missing")
filename=out/"GitHubHub-0.10.0-Portable-win-x64.zip"
with zipfile.ZipFile(filename,"w",zipfile.ZIP_DEFLATED) as z:
 for f in sorted(published.rglob("*")):
  if f.is_file():
   if f.suffix in {".db",".log"}:raise SystemExit("Runtime data must not be published")
   z.write(f,"GitHubHub/"+f.relative_to(published).as_posix())
archives.append(filename)
filename=out/"GitHubHub-0.10.0-Setup.zip"
with zipfile.ZipFile(filename,"w",zipfile.ZIP_DEFLATED) as z:
 for name in ("GitHubHub-0.10.0-win-x64.msi","installer-manifest.json","Test-CleanWindows.ps1","New-SandboxConfig.ps1","README-安装与验收.md","验收清单与测试报告.md","便携升级与回滚补跑报告.md"):
  z.write(out/name,"GitHubHubSetup/"+name)
 for evidence in sorted((out/"evidence").glob("*")):
  if evidence.is_file() and evidence.suffix in {".json",".log",".trx"}:z.write(evidence,"GitHubHubSetup/evidence/"+evidence.name)
archives.append(filename)
checks={}
for f in archives:
 with zipfile.ZipFile(f) as z:
  assert z.testzip() is None
  entries=z.namelist()
  assert not any('/runtime-data' in n or n.endswith(('.db','.db-wal','.db-shm')) or '/bin/' in n or '/obj/' in n for n in entries)
  if 'Source' in f.name:
   assert 'GitHubHub/src/GitHubHub.Infrastructure/Environments/ProjectTypeInspector.cs' in entries
   assert 'GitHubHub/tests/GitHubHub.Tests/AcceptanceRecoveryTests.cs' in entries
   assert len([n for n in entries if '/Migrations/20' in n and n.endswith('.cs') and not n.endswith('.Designer.cs')])==7
  if 'Portable' in f.name:assert 'GitHubHub/coreclr.dll' in entries
 checks[f.name]={"files":len(entries),"bytes":f.stat().st_size,"sha256":hashlib.sha256(f.read_bytes()).hexdigest(),"zipIntegrity":"ok","runtimeDataExcluded":True}
msi=out/"GitHubHub-0.10.0-win-x64.msi"
manifest=json.loads((out/"installer-manifest.json").read_text(encoding="utf-8"))
assert hashlib.sha256(msi.read_bytes()).hexdigest()==manifest["sha256"]
host=json.loads((root/"artifacts/acceptance-installer-host-result.json").read_text(encoding="utf-8-sig"))
assert host["passed"] and host["msiSha256"]==manifest["sha256"]
checks[msi.name]={"bytes":msi.stat().st_size,"sha256":manifest["sha256"],"authenticodeSigned":False,"hostInstallUninstallVerified":True,"cleanWindowsVerified":False}
for old in (out.parent/"package-verification.json",out.parent/"stage7-package-verification.json"):
 if old.exists():
  for name,data in json.loads(old.read_text(encoding="utf-8")).items():
   if isinstance(data,dict) and "sha256" in data:assert hashlib.sha256((out.parent/name).read_bytes()).hexdigest()==data["sha256"]
proofFile=root/"artifacts/acceptance-portable-upgrade-result.json"
if proofFile.exists():
 proof=json.loads(proofFile.read_text(encoding="utf-8"))
 counters=ET.parse(root/"artifacts/test-results/acceptance-portable-live.trx").find("{http://microsoft.com/schemas/VisualStudio/TeamTest/2010}ResultSummary/{http://microsoft.com/schemas/VisualStudio/TeamTest/2010}Counters").attrib
 assert proof["passed"] and counters["passed"]=="1" and counters["failed"]=="0"
 assert proof["backupRestoredToNewDirectoryAndVerified"] and proof["oldAndNewDirectoriesUnchangedAfterRollback"] and proof["originalDownloadAndPackageRegistrationRestored"]
 checks["portableUpgradeRollbackVerification"]={"verified":True,"utc":proof["utc"],"oldVersion":proof["previousRelease"]["tag"],"newVersion":proof["latestRelease"]["tag"],"rolledBackVersion":proof["rolledBackVersion"],"thirdPartyProgramsExecuted":proof["thirdPartyProgramsExecuted"],"systemInstallerRollbackVerified":False,"evidence":"evidence/acceptance-portable-upgrade-result.json"}
checks["historicalStage6And7PackagesUnchanged"]=True
(out/"package-verification.json").write_text(json.dumps(checks,indent=2),encoding="utf-8")
print(json.dumps(checks,indent=2))
