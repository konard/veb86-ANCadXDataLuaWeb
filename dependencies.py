"""Fetch the two projects at compatible revisions. Run from the repository root."""
from pathlib import Path
from subprocess import check_output, run

for project, revision in {
    "AcadHttpServer": "68d45d20f120cb92a0eceecb578943b472d39039",
    "acadPaletteSetXDATA": "697ee2f43676df1d6917248c39543581901a6fe0",
}.items():
    path = Path(".deps", project)
    if not path.exists():
        run(["git", "init", "-q", path], check=True)
        run(["git", "fetch", "--depth=1", f"https://github.com/veb86/{project}.git", revision], cwd=path, check=True)
        run(["git", "checkout", "--detach", revision], cwd=path, check=True)
    if check_output(["git", "rev-parse", "HEAD"], cwd=path, text=True).strip() != revision:
        raise SystemExit(f"Unexpected revision. Move {path} aside and retry.")
