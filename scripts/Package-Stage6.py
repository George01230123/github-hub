"""Package stage 6 with an explicit destination and an allowlist; never include runtime data."""
from pathlib import Path
import argparse
import zipfile
import hashlib

parser = argparse.ArgumentParser()
parser.add_argument("--output", type=Path, required=True)
args = parser.parse_args()
root = Path(__file__).resolve().parent.parent
output = args.output.resolve()
output.mkdir(parents=True, exist_ok=True)
excluded = {"bin", "obj", ".git", ".vs", "__pycache__"}
files = []
for folder in ("src", "tests", "docs", "scripts"):
    files.extend(f for f in (root / folder).rglob("*") if f.is_file() and not any(part in excluded for part in f.relative_to(root).parts))
files.extend(f for f in root.iterdir() if f.is_file() and (f.name == ".gitignore" or f.suffix in {".sln", ".slnx", ".json", ".md", ".props", ".targets", ".editorconfig"}))
if (root / ".config").exists():
    files.extend((root / ".config").rglob("*.json"))
files.extend(f for f in (root / "artifacts").glob("stage6-*") if f.is_file() and f.suffix in {".log", ".json"})
files.extend((root / "artifacts/test-results").glob("stage6-*.trx"))
source = output / "GitHubHub-CollectionsSubscriptions-Source.zip"
with zipfile.ZipFile(source, "w", zipfile.ZIP_DEFLATED) as archive:
    for file in sorted(set(files)):
        archive.write(file, "GitHubHub/" + file.relative_to(root).as_posix())
published = root / "artifacts/publish-stage6"
if not (published / "GitHubHub.App.exe").exists():
    raise SystemExit("Publish stage 6 before packaging")
binary = output / "GitHubHub-CollectionsSubscriptions-Windows.zip"
with zipfile.ZipFile(binary, "w", zipfile.ZIP_DEFLATED) as archive:
    for file in sorted(published.rglob("*")):
        if file.is_file():
            if file.suffix in {".db", ".log"}:
                raise SystemExit("Runtime data must not be in the publish directory")
            archive.write(file, "GitHubHub/" + file.relative_to(published).as_posix())
for file in (source, binary):
    print(file.name, file.stat().st_size, "bytes; SHA256", hashlib.sha256(file.read_bytes()).hexdigest())
