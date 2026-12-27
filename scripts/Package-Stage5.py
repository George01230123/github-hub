"""Package stage 5, excluding all user databases, logs, staged installers and downloaded programs."""
import pathlib
import zipfile

root = pathlib.Path(__file__).resolve().parent.parent
excluded = {"bin", "obj", ".git", ".vs", "runtime-data", "publish", "publish-stage4", "publish-stage5", "__pycache__"}
files = sorted(p for p in root.rglob("*") if p.is_file() and not any(x in excluded for x in p.relative_to(root).parts))
tree = ["GitHubHub/"] + ["  " + p.relative_to(root).as_posix() for p in files if p.relative_to(root).parts[0] != "artifacts"]
(root / "docs/directory-tree.txt").write_text("\n".join(tree) + "\n", encoding="utf-8")
source = root.parent / "GitHubHub-ProjectUpdateCenter-Source.zip"
with zipfile.ZipFile(source, "w", zipfile.ZIP_DEFLATED) as archive:
    for file in files:
        archive.write(file, pathlib.PurePosixPath("GitHubHub") / file.relative_to(root).as_posix())
published = root / "artifacts/publish-stage5"
binary = root.parent / "GitHubHub-ProjectUpdateCenter-Windows.zip"
with zipfile.ZipFile(binary, "w", zipfile.ZIP_DEFLATED) as archive:
    for file in sorted(published.rglob("*")):
        if file.is_file():
            archive.write(file, pathlib.PurePosixPath("GitHubHub") / file.relative_to(published).as_posix())
for file in (source, binary):
    print(file.name, file.stat().st_size, "bytes")
