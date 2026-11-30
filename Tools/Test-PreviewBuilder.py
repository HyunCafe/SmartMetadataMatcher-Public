#!/usr/bin/env python3
"""Disposable no-network tests for the one-command preview packaging workflow."""
import importlib.util
from pathlib import Path
import sys
from tempfile import TemporaryDirectory
from unittest.mock import patch
from zipfile import ZipFile

sys.dont_write_bytecode = True
home = Path(__file__).resolve().parent
spec = importlib.util.spec_from_file_location('preview_builder_under_test', home / 'Build-Preview.py')
b = importlib.util.module_from_spec(spec)
spec.loader.exec_module(b)
vspec = importlib.util.spec_from_file_location('preview_verifier_under_test', home / 'Verify-Package.py')
verify = importlib.util.module_from_spec(vspec)
vspec.loader.exec_module(verify)
checks = 0


def ok(value, message):
    global checks
    assert value, message
    checks += 1


def rejected(action, message):
    global checks
    try:
        action()
    except RuntimeError:
        checks += 1
    else:
        raise AssertionError(message)


with TemporaryDirectory(prefix='smm-preview-fixture-') as d:
    root = Path(d) / 'source'
    releases = Path(d) / 'Releases' / 'SmartMetadataMatcher'
    (root / 'bin/Release/net462').mkdir(parents=True)
    (root / 'Source').mkdir()
    (root / 'extension.yaml').write_text('Id: ' + b.EXTENSION_ID + '\nModule: SmartMetadataMatcher.dll\nVersion: 0.5.59\n', encoding='utf-8')
    (root / 'Source/Plugin.cs').write_text('[assembly: AssemblyVersion("0.5.59.0")]\n[assembly: AssemblyFileVersion("0.5.59.0")]\n', encoding='utf-8')
    (root / 'bin/Release/net462/SmartMetadataMatcher.dll').write_bytes(b'MZ' + b'Z'*2048)
    ok(b.current_version(root) == '0.5.59', 'version agrees')
    with patch.object(b, 'run', side_effect=lambda args, cwd: verify.verify(args[-1], cwd)):
        p = b.make_preview(root, releases, '0.5.59')
        ok(p.is_file(), 'packaged preview exists')
        with ZipFile(p) as z:
            ok(set(z.namelist()) == set(b.MEMBERS), 'minimal package')
        ok(verify.verify(p, root).lower() == b.sha(p), 'verified exact built bytes')
        ok((releases / (p.name + '.sha256')).exists(), 'checksum retained')
        same = b.make_preview(root, releases, '0.5.59')
        ok(same == p, 'identical preview reused')
        (root / 'bin/Release/net462/SmartMetadataMatcher.dll').write_bytes(b'MZ' + b'Q'*2048)
        rejected(lambda: b.make_preview(root, releases, '0.5.59'), 'different same-version bytes replaced')
        ok(p.is_file() and b.sha(p) == b.sha(same), 'different candidate did not erase old installer')
    (root / 'Source/Plugin.cs').write_text('[assembly: AssemblyVersion("0.5.58.0")]\n[assembly: AssemblyFileVersion("0.5.59.0")]\n')
    rejected(lambda: b.current_version(root), 'mismatched assembly version accepted')
    (root / 'Source/Plugin.cs').write_text('[assembly: AssemblyVersion("0.5.59.0")]\n[assembly: AssemblyFileVersion("0.5.59.0")]\n')
    (root / 'extension.yaml').write_text('Id: invalid\nModule: SmartMetadataMatcher.dll\nVersion: 0.5.59\n')
    rejected(lambda: b.current_version(root), 'wrong extension GUID accepted')
    (root / 'extension.yaml').write_text('Id: ' + b.EXTENSION_ID + '\nModule: SmartMetadataMatcher.dll\nVersion: 0.5.59\n')
    old = releases / 'SmartMetadataMatcher-v0.5.58-DesignC-Preview.pext'
    old.write_bytes(b'previous')
    (releases / (old.name + '.sha256')).write_text('old checksum\n')
    newer = releases / 'SmartMetadataMatcher-v0.5.60-DesignC-Preview.pext'
    newer.write_bytes(b'future preview')
    official = releases / 'SmartMetadataMatcher-v0.5.17-beta.pext'
    official.write_bytes(b'official')
    b.archive_old_previews(releases, p)
    ok((releases / 'Archive' / old.name).exists() and not old.exists(), 'only old preview archived')
    ok((releases / 'Archive' / (old.name + '.sha256')).exists(), 'paired checksum archived')
    ok(newer.is_file() and official.is_file(), 'newer and official artifacts preserved')
    collision = releases / 'SmartMetadataMatcher-v0.5.57-DesignC-Preview.pext'
    collision.write_bytes(b'original')
    (releases / 'Archive' / collision.name).write_bytes(b'existing')
    b.archive_old_previews(releases, p)
    ok(collision.is_file(), 'archive collision preserved both artifacts')
    ok(b.preview_tuple('SmartMetadataMatcher-v0.5.59-DesignC-Preview.pext') == (0,5,59), 'version parsing')
    ok(b.preview_tuple('arbitrary-file.pext') is None, 'unknown preview not classified')
print('PASS:', checks, 'disposable preview builder tests; no Windows build, Playnite or network')
