#!/usr/bin/env python3
"""Guarded Windows preview build for the *current* SmartMetadataMatcher checkout.

No Git operations, Playnite metadata writes or unattended installation. Running
with --launch asks Windows to open the verified .pext (Playnite still asks consent).
"""
import argparse
import hashlib
import os
from pathlib import Path
import re
import shutil
import subprocess
import sys
import tempfile
import zipfile

sys.dont_write_bytecode = True

EXTENSION_ID = '11D77564-F56F-5BF3-9CBB-7BB0CB427537'
MEMBERS = ('SmartMetadataMatcher.dll', 'extension.yaml')
PREVIEW_RE = re.compile(r'^SmartMetadataMatcher-v(\d+)\.(\d+)\.(\d+)-.*Preview\.pext$', re.I)


def fail(message):
    raise RuntimeError(message)


def sha(path):
    h = hashlib.sha256()
    with open(path, 'rb') as stream:
        for block in iter(lambda: stream.read(1024 * 1024), b''):
            h.update(block)
    return h.hexdigest()


def run(command, root):
    args = [str(x) for x in command]
    print('\n> ' + ' '.join(args), flush=True)
    result = subprocess.run(args, cwd=str(root), check=False)
    if result.returncode:
        fail('Exit {} from {}'.format(result.returncode, args[0]))


def current_version(root):
    manifest = (root / 'extension.yaml').read_text(encoding='utf-8-sig')
    plugin = (root / 'Source' / 'Plugin.cs').read_text(encoding='utf-8-sig')
    versions = re.findall(r'(?m)^Version:\s*(\d+\.\d+\.\d+)\s*$', manifest)
    if len(versions) != 1:
        fail('Missing/ambiguous extension.yaml Version')
    version = versions[0]
    if len(re.findall(r'(?mi)^Id:\s*' + re.escape(EXTENSION_ID) + r'\s*$', manifest)) != 1:
        fail('Unexpected extension ID')
    if len(re.findall(r'(?m)^Module:\s*SmartMetadataMatcher\.dll\s*$', manifest)) != 1:
        fail('Unexpected plugin module')
    for marker in ('AssemblyVersion', 'AssemblyFileVersion'):
        values = re.findall(r'\[assembly:\s*' + marker + r'\("([^"]+)"\)\]', plugin)
        if values != [version + '.0']:
            fail('{} does not match extension.yaml {}'.format(marker, version))
    return version


def require_safe_checkout(root, releases):
    for path in (root / 'extension.yaml', root / 'Source/Plugin.cs',
                 root / 'SmartMetadataMatcher.csproj', root / 'Tests/NameRulesTests.csproj',
                 root / 'Tools/Public-Release-Check.py', root / 'Tools/Verify-Package.py'):
        if not path.is_file() or path.is_symlink():
            fail('Missing or linked source: {}'.format(path))
    for path in (root, releases, releases.parent):
        if path.is_symlink():
            fail('Refusing linked root/release directory: {}'.format(path))


def make_preview(root, releases, version):
    dll = root / 'bin/Release/net462/SmartMetadataMatcher.dll'
    yaml = root / 'extension.yaml'
    if not dll.is_file() or dll.is_symlink() or dll.stat().st_size < 1024:
        fail('Release DLL is missing/invalid')
    releases.mkdir(parents=True, exist_ok=True)
    target = releases / ('SmartMetadataMatcher-v{}-DesignC-Preview.pext'.format(version))
    if target.is_symlink():
        fail('Refusing linked preview target')
    handle, name = tempfile.mkstemp(prefix='.smm-preview-', suffix='.pext', dir=str(releases))
    os.close(handle)
    temp = Path(name)
    try:
        with zipfile.ZipFile(str(temp), 'w', compression=zipfile.ZIP_DEFLATED) as z:
            for path, arc in ((dll, MEMBERS[0]), (yaml, MEMBERS[1])):
                info = zipfile.ZipInfo(arc, date_time=(2020, 1, 1, 0, 0, 0))
                info.compress_type = zipfile.ZIP_DEFLATED
                info.external_attr = 0o644 << 16
                z.writestr(info, path.read_bytes(), compress_type=zipfile.ZIP_DEFLATED, compresslevel=9)
        run([sys.executable, root / 'Tools/Verify-Package.py', temp], root)
        digest = sha(temp)
        checksum = releases / (target.name + '.sha256')
        expected = '{}  {}\n'.format(digest, target.name)
        # Reject *all* existing conflicting assets before changing any release file.
        if target.exists() and sha(target) != digest:
            fail('Same-version preview exists with DIFFERENT bytes. Bump the extension version; existing preview preserved.')
        if checksum.is_symlink():
            fail('Refusing linked checksum')
        if checksum.exists() and checksum.read_text(encoding='ascii') != expected:
            fail('Existing checksum differs; preserving it and the installer')
        if not target.exists():
            os.replace(str(temp), str(target))
            print('PREVIEW CREATED:', target)
        else:
            print('PREVIEW REUSED: exact verified same-version bytes')
        if not checksum.exists():
            checksum.write_text(expected, encoding='ascii')
        print('PREVIEW SHA256:', digest)
        return target
    finally:
        if temp.exists():
            temp.unlink()


def preview_tuple(name):
    match = PREVIEW_RE.fullmatch(name)
    if match is None:
        return None
    return tuple(int(v) for v in match.groups())


def archive_old_previews(releases, current):
    current_version = preview_tuple(current.name)
    if current_version is None:
        fail('Unexpected current preview naming')
    for candidate in sorted(releases.glob('*.pext')):
        if candidate == current or candidate.is_symlink():
            continue
        old_version = preview_tuple(candidate.name)
        if old_version is None or old_version >= current_version:
            continue  # Never move official, unrecognized, same-version or newer builds.
        destination_dir = releases / 'Archive'
        if destination_dir.is_symlink():
            fail('Refusing linked archive directory')
        dest = destination_dir / candidate.name
        old_sum = releases / (candidate.name + '.sha256')
        dest_sum = destination_dir / old_sum.name
        # Preflight every destination to avoid destructive/partial moves.
        if dest.exists() or dest.is_symlink() or (old_sum.exists() and (dest_sum.exists() or dest_sum.is_symlink())):
            print('PRESERVED old preview (archive collision):', candidate.name)
            continue
        destination_dir.mkdir(parents=True, exist_ok=True)
        shutil.move(str(candidate), str(dest))
        if old_sum.is_file() and not old_sum.is_symlink():
            shutil.move(str(old_sum), str(dest_sum))
        print('ARCHIVED older preview:', candidate.name)


def build(root, releases, launch):
    if os.name != 'nt':
        fail('Windows is required for the .NET Framework/Playnite build')
    require_safe_checkout(root, releases)
    version = current_version(root)
    print('CHECKOUT:', root, '\nVERSION:', version, '\nOUTPUT:', releases, flush=True)
    if subprocess.check_output(['git', 'status', '--porcelain'], cwd=str(root), text=True).strip():
        fail('Commit or stash source changes before building a preview')
    run([sys.executable, root / 'Tools/Public-Release-Check.py'], root)
    run([sys.executable, root / 'Tools/Verify-Source.py', '--all'], root)
    run(['dotnet', 'build', root / 'SmartMetadataMatcher.csproj', '-c', 'Release'], root)
    run(['dotnet', 'build', root / 'Tests/NameRulesTests.csproj', '-c', 'Release'], root)
    test_exe = root / 'Tests/bin/Release/net462/SmartMetadataMatcher.Tests.exe'
    if not test_exe.is_file():
        fail('Offline .NET test executable missing')
    run([test_exe], root)
    candidate = make_preview(root, releases, version)
    archive_old_previews(releases, candidate)
    print('\nPASS: source checks, Windows Release compilation, offline C# tests, .pext integrity.')
    print('NOT TESTED: real Playnite metadata import/undo/recovery.')
    if launch:
        print('OPENING installer via Windows file association; Playnite approval still required.')
        try:
            os.startfile(str(candidate))
        except OSError as exc:
            print('INSTALLER DID NOT OPEN: {}. Double-click: {}'.format(exc, candidate))
            raise
    else:
        print('Installer available for manual opening:', candidate)
    return candidate


def main():
    ap = argparse.ArgumentParser(description=__doc__)
    ap.add_argument('--launch', action='store_true', help='Open verified .pext; Playnite must still approve installation')
    ap.add_argument('--project', type=Path, help='Override checkout; default is parent of Tools')
    ap.add_argument('--releases', type=Path, help='Override release directory')
    args = ap.parse_args()
    root = (args.project or Path(__file__).resolve().parent.parent).resolve()
    releases = (args.releases or Path(os.environ.get('SMM_RELEASE_DIR', str(root / 'Releases/Preview')))).absolute()
    build(root, releases, args.launch)


if __name__ == '__main__':
    try:
        main()
    except (OSError, ValueError, RuntimeError, zipfile.BadZipFile, subprocess.SubprocessError) as exc:
        print('\nSTOP:', exc, file=sys.stderr, flush=True)
        sys.exit(1)
