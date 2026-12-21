"""Stage local widget assets and assemble the Release bundle after npm ci and dotnet build."""
import argparse
import hashlib
from pathlib import Path
import re
import shutil
import sys
import xml.etree.ElementTree as ET
from zipfile import ZIP_DEFLATED, ZipFile

version = ET.parse("src/ANcadXDataLuaWeb.csproj").findtext("PropertyGroup/Version")
if not re.fullmatch(r"[0-9]+\.[0-9]+\.[0-9]+", version or ""):
    raise SystemExit("Expected a numeric major.minor.patch project version")
parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument("--version", action="version", version=version)
parser.add_argument("--widgets", action="store_true", help="only stage browser assets")
parser.add_argument("--external-http", action="store_true", help="only build the plain bundle without AcadHttpServer")
args = parser.parse_args()

vendor = Path("widgets/ancad-web/vendor")
vendor.mkdir(exist_ok=True)
for package, files in {
    "jquery": ["dist/jquery.min.js", "LICENSE.txt"],
    "tabulator-tables": ["dist/js/tabulator.min.js", "dist/css/tabulator.min.css", "LICENSE"],
    "jstree": ["dist/jstree.min.js", "dist/themes/default/style.min.css",
               "dist/themes/default/32px.png", "dist/themes/default/40px.png",
               "dist/themes/default/throbber.gif", "LICENSE-MIT"],
}.items():
    for file in files:
        name = package + ".LICENSE.txt" if file.startswith("LICENSE") else Path(file).name
        shutil.copyfile(Path("node_modules", package, file), vendor / name)

if args.widgets:
    sys.exit()

bundle = Path("dist/ANCadXDataLuaWeb.bundle")
if bundle.exists():
    shutil.rmtree(bundle)
contents = bundle / "Contents"
manifest = ET.parse("bundle/PackageContents.xml")
manifest.getroot().set("AppVersion", version)
if args.external_http:
    for components in manifest.findall("Components"):
        components.remove(components.find("ComponentEntry[@AppName='AcadHttpServer']"))

for folder, output in {
    "AutoCAD2020": Path("src/bin/Release/23.1.0/net48"),
    "AutoCAD2021-2024": Path("src/bin/Release/net48"),
}.items():
    target = contents / folder
    target.mkdir(parents=True)
    for dll in output.glob("*.dll"):
        if args.external_http and dll.name == "AutoCADHttp.dll":
            continue
        shutil.copy(dll, target)
    required = ["ANcadXDataLuaWeb", "AcadPaletteSetXData.Core", "MoonSharp.Interpreter",
                "Microsoft.Data.Sqlite", "ClosedXML"]
    if not args.external_http:
        required.append("AutoCADHttp")
        shutil.copy("bundle/AutoCADHttp.settings.json", target)
    for dll in required:
        if not (target / (dll + ".dll")).is_file():
            raise SystemExit(f"Missing assembly {dll} in {output}")
    native = Path("runtimes/win-x64/native")
    (target / native).mkdir(parents=True)
    shutil.copy(output / native / "e_sqlite3.dll", target / native)

manifest.write(bundle / "PackageContents.xml", encoding="utf-8", xml_declaration=True)
web = contents / "widgets/ancad-web"
shutil.copytree("widgets/ancad-web", web)
for path in Path("profiles").iterdir():
    if not path.is_dir():
        continue
    shutil.copytree(path, contents / "profiles" / path.name, ignore=shutil.ignore_patterns("widgets"))
    if (path / "widgets").is_dir():
        shutil.copytree(path / "widgets", web / "profiles" / path.name)
print(bundle)
print(shutil.make_archive(str(bundle), "zip", bundle.parent, bundle.name))

if not args.external_http:
    archive = bundle.parent / f"ANCadXDataLuaWeb-manual-install-v{version}.zip"
    plugins = Path("AppData/Roaming/Autodesk/ApplicationPlugins")
    with ZipFile(archive, "w", ZIP_DEFLATED) as package:
        for name in ("INSTALL.md", "install.cmd", "uninstall.cmd"):
            package.write(Path("installer_manual", name), name)
        for path in sorted(bundle.rglob("*")):
            if path.is_file():
                package.write(path, plugins / path.relative_to(bundle.parent))
    with archive.open("rb") as file:
        digest = hashlib.file_digest(file, "sha256").hexdigest()
    (bundle.parent / "release-manifest.txt").write_text(f"{digest}  {archive.name}\n", encoding="ascii")
    print(archive)
