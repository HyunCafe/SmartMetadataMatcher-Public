#!/usr/bin/env python3
"""Read-only checkout consistency check for Smart Metadata Matcher."""
import re
import subprocess
import sys
import xml.etree.ElementTree as ET
from pathlib import Path

if sys.argv[1:] not in ([], ["--all"]):
    raise SystemExit("Usage: python Tools/Verify-Source.py [--all]")

root = Path(__file__).resolve().parent.parent
problems = []
manifest = (root / "extension.yaml").read_text(encoding="utf-8-sig")
plugin = (root / "Source/Plugin.cs").read_text(encoding="utf-8-sig")
versions = re.findall(r"(?m)^Version:[ \t]*(\d+\.\d+\.\d+)[ \t]*$", manifest)
for attribute in ("AssemblyVersion", "AssemblyFileVersion"):
    if len(versions) != 1 or f'{attribute}("{versions[0]}.0")' not in plugin:
        problems.append("Manifest and assembly versions differ: " + attribute)

for project, folder, pattern in (
    ("SmartMetadataMatcher.csproj", "Source", "*.cs"),
    ("Tests/NameRulesTests.csproj", "Tests", "*Tests.cs"),
):
    path = root / project
    try:
        tree = ET.parse(path)
        includes = [(path.parent / node.attrib["Include"]).resolve()
                    for node in tree.iter("Compile") if "Include" in node.attrib]
        expected = {p.resolve() for p in (root / folder).rglob(pattern)}
        local = {p for p in includes if (root / folder) in p.parents}
        if not expected or expected != local:
            problems.append(f"{project}: compile inventory differs from {folder}")
        if len(includes) != len(set(includes)) or any(not p.is_file() for p in includes):
            problems.append(f"{project}: missing or duplicate compile registration")
    except (ET.ParseError, OSError) as ex:
        problems.append(f"{project}: {type(ex).__name__}")

program = (root / "Tests/NameRulesTests.cs").read_text(encoding="utf-8-sig")
for path in (root / "Tests").glob("*Tests.cs"):
    if path.name != "NameRulesTests.cs" and not re.search(
        rf"(?m)^\s*{re.escape(path.stem)}\.Run\(\);", program
    ):
        problems.append("Test suite not invoked: " + path.stem)


def require(file, fragments, label):
    content = (root / file).read_text(encoding="utf-8-sig")
    if not all(fragment in content for fragment in fragments):
        problems.append(label)


require("Source/LibraryWorkspacePreview.cs", (
    "WorkspaceReviewContract.Capture(plan,verifiedTargets,verifiedDetails)",
    "backup.IsChecked!=true", "WorkspaceNativeSingleImport.Execute(",
    "WorkspaceNativeConfirmedBatch.Execute(",
), "Workspace imports require exact review and explicit backup approval")
require("Source/WorkspaceImportCoordinator.cs", (
    'if (reviewed == null) throw', "reviewed.EnsureOneCurrent(gameId,",
    "return CatalogEnrichmentWriter.ApplyOne(",
), "The writer entry point requires the current approved review")
require("Source/CatalogEnrichmentWriter.cs", (
    "CatalogRecoveryConsistency.Inspect(", "journal.MediaStaging.Begin(",
    "journal.Prepare(e)", "journal.Commit(e.OperationId)",
), "Writes must preserve recovery inspection and journal stages")
require("Source/WorkspaceHistoryUndo.cs", (
    "EnrichmentPlan.IsLatestUndoPrefix(", "new MetadataJournal(dataPath)",
), "History must retain ordered undo and the legacy metadata reader")
require("Tools/Build-Preview.py", ("Tools/Verify-Package.py",),
        "The preview builder must verify its compiled package")

if problems:
    for problem in problems:
        print("STOP:", problem)
    sys.exit(1)
print("PASS: source versions, compile inventories, test runner wiring and native write boundaries")


if sys.argv[1:] == ["--all"]:
    scripts = sorted((root / "Tools").glob("Test-*.py"))
    if len(scripts) < 40:
        raise SystemExit("STOP: unexpected regression script inventory")
    for args in [(root / "Tools/Verify-RC.py", "--self-test")] + [(p,) for p in scripts]:
        result = subprocess.run([sys.executable, *map(str, args)], cwd=root)
        if result.returncode:
            raise SystemExit(f"STOP: {args[0].name} returned {result.returncode}")
    print(f"PASS: complete source gate ran {len(scripts)} regression scripts and RC checks")
