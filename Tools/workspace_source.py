"""Read every workspace partial for source-level integration assertions."""


def read_workspace(root):
    directory = root / "Source"
    main = directory / "LibraryWorkspacePreview.cs"
    parts = sorted(directory.glob("LibraryWorkspacePreview.*.cs"))
    return "\n".join(path.read_text(encoding="utf-8-sig") for path in [main] + parts)
