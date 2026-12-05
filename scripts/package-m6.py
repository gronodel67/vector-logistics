"""Package the two M6 desktop Players without publishing."""
import argparse
import hashlib
import json
import os
import re
import tarfile
import tempfile
import zipfile
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
OUT = ROOT / 'out/M6'
PLAYER = {'windows': 'VectorLogistics.exe', 'linux': 'VectorLogistics.x86_64'}
FILE_LIMIT = 60 * 1024**3
EXCLUDED = re.compile(r'(donotship|^debug$|^backup$|^previous-|^staging-|credentials|password)', re.I)


def hash_file(path):
    with path.open('rb') as handle:
        return hashlib.file_digest(handle, 'sha256').hexdigest()


def read_player(platform, source, profile):
    directory = source / platform / 'player'
    manifest = json.loads((directory / 'BuildManifest.json').read_text(encoding='utf-8-sig'))
    inputs = directory / 'SourceInputs.json'
    if manifest.get('playerProfile') != profile or manifest['sourceInputsSha256'] != hash_file(inputs):
        raise ValueError(f'Unverified {profile} inputs for {platform}')
    expected_api = {'windows': 'Direct3D11', 'linux': 'OpenGLCore'}
    if manifest['graphics'] != expected_api[platform]:
        raise ValueError(f'Unexpected graphics API for {platform}')
    for name in (PLAYER[platform], 'LAUNCH.txt', 'THIRD_PARTY_NOTICES'):
        if not (directory / name).exists():
            raise FileNotFoundError(directory / name)
    entries = []
    for path in sorted(directory.rglob('*')):
        relative = path.relative_to(directory)
        if path.is_symlink() or any(EXCLUDED.search(component) for component in relative.parts):
            raise ValueError(f'Unexpected path: {relative}')
        if path.is_file():
            if path.suffix.lower() in {'.pdb', '.blend', '.wav', '.bak', '.pem', '.pfx'}:
                raise ValueError(f'Unexpected file: {relative}')
            entries.append((path, relative.as_posix()))
    size = sum(path.stat().st_size for path, _ in entries)
    if size > FILE_LIMIT:
        raise ValueError(f'{platform} exceeds the installed size limit')
    return manifest, entries, size


def package(platform, entries, temporary):
    if platform == 'windows':
        with zipfile.ZipFile(temporary, 'w', zipfile.ZIP_DEFLATED, compresslevel=6) as archive:
            for path, name in entries:
                archive.write(path, name)
        with zipfile.ZipFile(temporary) as archive:
            if archive.testzip() or archive.namelist() != [name for _, name in entries]:
                raise ValueError('ZIP validation failed')
    else:
        with tarfile.open(temporary, 'w:gz', format=tarfile.PAX_FORMAT) as archive:
            for path, name in entries:
                info = archive.gettarinfo(path, name)
                executable = name in {PLAYER[platform], 'UnityCrashHandler64'}
                info.mode = 0o755 if executable else 0o644
                info.uid = info.gid = 0
                info.uname = info.gname = ''
                with path.open('rb') as payload:
                    archive.addfile(info, payload)
        with tarfile.open(temporary, 'r:gz') as archive:
            if archive.getnames() != [name for _, name in entries] or not archive.getmember(PLAYER[platform]).mode & 0o111:
                raise ValueError('Linux archive validation failed')
            for path, name in entries:
                with archive.extractfile(name) as payload:
                    if hashlib.file_digest(payload, 'sha256').hexdigest() != hash_file(path):
                        raise ValueError(f'Linux archive mismatch: {name}')


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--candidate', type=Path, help='closed-test build directory containing windows/player and linux/player')
    parser.add_argument('--output', type=Path, help='output directory for a closed-test candidate')
    args = parser.parse_args()
    if bool(args.candidate) != bool(args.output):
        parser.error('--candidate and --output must be supplied together')
    profile = 'diagnostics' if args.candidate else 'public'
    source = args.candidate.resolve() if args.candidate else OUT / 'release'
    output = args.output.resolve() if args.output else OUT
    output.mkdir(parents=True, exist_ok=True)
    players = {platform: read_player(platform, source, profile) for platform in PLAYER}
    windows, linux = (players[p][0] for p in PLAYER)
    for key in ('buildId', 'sourceInputsSha256', 'configHash', 'rules', 'unity', 'revision', 'pipeline'):
        if windows[key] != linux[key]:
            raise ValueError(f'Windows/Linux disagree on {key}')
    build = windows['buildId']
    if not re.fullmatch(r'[a-z0-9.-]+', build) or '..' in build:
        raise ValueError('Invalid build identifier')
    with tempfile.TemporaryDirectory(prefix='package-', dir=output) as staging:
        artifacts = []
        for platform, (_, entries, size) in players.items():
            suffix = 'zip' if platform == 'windows' else 'tar.gz'
            target = f'{build}-{platform}-x64.{suffix}'
            path = Path(staging) / target
            package(platform, entries, path)
            artifacts.append({
                'platform': platform, 'file': target, 'sha256': hash_file(path),
                'archiveBytes': path.stat().st_size, 'installedBytes': size,
            })
        files = {
            'checksums.sha256': ''.join(f"{row['sha256']}  {row['file']}\n" for row in artifacts),
            'Packages.json': json.dumps({
                'buildId': build, 'sourceInputsSha256': windows['sourceInputsSha256'],
                'ownerAcceptance': 'pending', 'artifacts': artifacts,
            }, indent=2) + '\n',
        }
        for name, body in files.items():
            (Path(staging) / name).write_text(body, encoding='utf-8', newline='\n')
        # Validate both candidates before replacing any output.
        for name in [row['file'] for row in artifacts] + list(files):
            os.replace(Path(staging) / name, output / name)


if __name__ == '__main__':
    main()
