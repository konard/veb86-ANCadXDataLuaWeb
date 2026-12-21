"""Stage local widget assets and assemble the Release bundle after npm ci and dotnet build."""
from pathlib import Path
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

bundle = Path("dist/ANcadXDataLuaWeb.bundle")
if bundle.exists():
    shutil.rmtree(bundle)
contents = bundle / "Contents"
contents.mkdir(parents=True)
manifest = ET.parse("bundle/PackageContents.xml")
components = manifest.find("Components")
if "--external-http" in sys.argv:
    components.remove(components.find("ComponentEntry[@AppName='AcadHttpServer']"))
else:
    shutil.copy(".deps/AcadHttpServer/src/AutoCADHttp/bin/Release/AutoCADHttp.dll", contents)
    shutil.copy("bundle/AutoCADHttp.settings.json", contents)
manifest.write(bundle / "PackageContents.xml", encoding="utf-8", xml_declaration=True)

output = Path("src/bin/Release/net48")
for dll in output.glob("*.dll"):
    shutil.copy(dll, contents)
native = Path("runtimes/win-x64/native")
(contents / native).mkdir(parents=True)
shutil.copy(output / native / "e_sqlite3.dll", contents / native)
for dll in ["ANcadXDataLuaWeb", "AcadPaletteSetXData.Core", "MoonSharp.Interpreter", "Microsoft.Data.Sqlite", "ClosedXML"]:
    if not (contents / (dll + ".dll")).is_file():
        raise SystemExit(f"Missing assembly {dll}")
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
