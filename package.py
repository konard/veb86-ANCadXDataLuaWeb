"""Stage local widget assets and assemble the Release bundle after npm ci and dotnet build."""
from pathlib import Path
import re
import shutil
import sys
import xml.etree.ElementTree as ET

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

if "--widgets" in sys.argv:
    sys.exit()

version = ET.parse("src/ANcadXDataLuaWeb.csproj").findtext("PropertyGroup/Version")
if not re.fullmatch(r"[0-9]+\.[0-9]+\.[0-9]+", version or ""):
    raise SystemExit("Expected a numeric major.minor.patch project version")

bundle = Path("dist/ANCadXDataLuaWeb.bundle")
if bundle.exists():
    shutil.rmtree(bundle)
contents = bundle / "Contents"
manifest = ET.parse("bundle/PackageContents.xml")
manifest.getroot().set("AppVersion", version)
external = "--external-http" in sys.argv
if external:
    for components in manifest.findall("Components"):
        components.remove(components.find("ComponentEntry[@AppName='AcadHttpServer']"))

for folder, output in {
    "AutoCAD2020": Path("src/bin/Release/23.1.0/net48"),
    "AutoCAD2021-2024": Path("src/bin/Release/net48"),
}.items():
    target = contents / folder
    target.mkdir(parents=True)
    for dll in output.glob("*.dll"):
        if external and dll.name == "AutoCADHttp.dll":
            continue
        shutil.copy(dll, target)
    required = ["ANcadXDataLuaWeb", "AcadPaletteSetXData.Core", "MoonSharp.Interpreter",
                "Microsoft.Data.Sqlite", "ClosedXML"]
    if not external:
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
