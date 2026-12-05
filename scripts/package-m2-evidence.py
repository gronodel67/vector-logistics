"""Freeze M2 sources and registered evidence without altering historical files."""
from pathlib import Path
from datetime import datetime, timezone
import hashlib
import json
import re
import subprocess
import zipfile

ROOT = Path(__file__).resolve().parents[1]
REPORT = ROOT / 'docs/reports/M2-20261106'
OUTPUT = ROOT / 'out/M2'


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def main():
    files = set()

    def add(path):
        path = path.resolve()
        path.relative_to(ROOT)
        if path.is_file():
            files.add(path)

    registry = json.loads((REPORT / 'verification.json').read_text(encoding='utf-8-sig'))
    for record in registry['evidence']:
        path = ROOT / record['path']
        if digest(path) != record['sha256']:
            raise RuntimeError(f'Evidence changed: {record["path"]}')
        add(path)
        for name in ('BuildManifest.json', 'SourceInputs.json', 'config.json', 'run.json', 'commands.json',
                     'editor.log', 'player.log', 'run.log', 'io-context.json', 'progress.json',
                     'motion-progress.json', 'navigation-geometry.json', 'edge-diagnostics.json', 'social-transitions.json',
                     'interrupted.json', 'power-observations.json'):
            add(path.parent / name)
        for observation in (path.parent / 'motion-observations').glob('*.json'):
            add(observation)
        for journal in path.parent.glob('*.csv'):
            add(journal)
        if path.suffix == '.json':
            data = json.loads(path.read_text(encoding='utf-8-sig'))
            if path.name == 'visual.json':
                for capture in data['captures']:
                    image = (path.parent / capture['file']).resolve()
                    image.relative_to(path.parent.resolve())
                    add(image)
            if path.name in ('performance.json', 'soak.json'):
                for pattern in ('*.csv', 'checkpoint-*.vlm'):
                    for sample in path.parent.glob(pattern):
                        add(sample)
            if path.name == 'compatibility.json':
                for child in path.parent.rglob('*.json'):
                    if 'runtime' not in child.relative_to(path.parent).parts:
                        add(child)

    manifests = []
    authored = None
    for platform in ('windows', 'linux'):
        player = OUTPUT / platform / 'player'
        manifest = json.loads((player / 'BuildManifest.json').read_text(encoding='utf-8-sig'))
        if digest(player / 'SourceInputs.json') != manifest['sourceInputsSha256']:
            raise RuntimeError(f'{platform}: SourceInputs checksum mismatch')
        inputs = json.loads((player / 'SourceInputs.json').read_text(encoding='utf-8-sig'))
        current = {item['path']: item['sha256'] for item in inputs if item['path'].startswith('Assets/')}
        if authored is not None and current != authored:
            raise RuntimeError('Player sources differ')
        authored = current
        for name in ('BuildManifest.json', 'SourceInputs.json'):
            add(player / name)
        manifests.append(manifest)
        for item in inputs:
            add(ROOT / item['path'])
            add(ROOT / (item['path'] + '.meta'))
    if len({m['buildId'] for m in manifests}) != 1:
        raise RuntimeError('Player build IDs differ')
    overlays = {}
    overlay_notes = []
    for path, expected in authored.items():
        source = ROOT / path
        if digest(source) == expected:
            continue
        if path == 'Assets/VectorLogistics/Content/M0Content.asset':
            # TownBuildCli injects the candidate ID for the build and restores
            # the source template afterwards. Freeze the exact built bytes;
            # never rewrite the owner's workspace to prepare an archive.
            data = re.sub(rb'(?m)^  BuildId: [^\r\n]+',
                          b'  BuildId: ' + manifests[0]['buildId'].encode('ascii'), source.read_bytes())
            if hashlib.sha256(data).hexdigest() == expected:
                overlays[source.resolve()] = data
                overlay_notes.append(dict(path=path, reason='Verified build-time BuildId injection',
                                          workspaceSha256=digest(source), archivedSha256=expected))
                continue
        raise RuntimeError(f'Workspace differs from built asset: {path}')

    for folder in ('docs/reports/M2-20261106', 'licenses', 'docs/schemas', 'scripts', 'art-source/town'):
        for path in (ROOT / folder).rglob('*'):
            if path.is_file() and '__pycache__' not in path.parts and path.suffix not in ('.pyc', '.blend1'):
                add(path)
    for path in (ROOT / 'tests/CoreHarness').rglob('*'):
        if path.is_file() and not {'bin', 'obj'}.intersection(path.relative_to(ROOT / 'tests/CoreHarness').parts):
            add(path)
    for pattern in ('*.cs', '*.py', '*.ps1'):
        for path in (ROOT / 'out/M2/harness').glob(pattern):
            add(path)
    for path in (ROOT / 'docs').glob('*.md'):
        add(path)
    for path in (ROOT / 'docs/art/concepts').glob('m2-town-*'):
        add(path)
    for name in ('README.md', 'CHANGELOG.md', 'AGENTS.md', '.gitattributes', '.gitignore'):
        add(ROOT / name)
    # A source snapshot contains the untracked M2 files as well as the tracked
    # diff. Library/Temp/out Players and the owner's reference/ are excluded.
    for path in (ROOT / 'Assets/VectorLogistics').rglob('*.meta'):
        add(path)
    for folder in ('Packages', 'ProjectSettings'):
        for path in (ROOT / folder).rglob('*'):
            add(path)

    revision = subprocess.run(['git', 'rev-parse', 'HEAD'], cwd=ROOT, check=True, capture_output=True).stdout.decode().strip()
    diff = subprocess.run(['git', 'diff', '--no-ext-diff', '--binary', 'HEAD', '--',
                           'Assets/VectorLogistics', 'Packages', 'ProjectSettings', 'scripts',
                           'docs', 'art-source/town', 'tests/CoreHarness', 'README.md', 'CHANGELOG.md', 'AGENTS.md'], cwd=ROOT, check=True, capture_output=True).stdout
    stamp = datetime.now(timezone.utc).strftime('%Y%m%dT%H%M%SZ')
    archive = OUTPUT / f'{manifests[0]["buildId"]}-evidence-{stamp}.zip'
    if archive.resolve().parent != OUTPUT.resolve():
        raise RuntimeError('Invalid build ID in evidence archive path')
    if archive.exists():
        raise RuntimeError('Evidence archive already exists; historical archives are immutable')
    temporary = archive.with_suffix('.zip.tmp')
    index = dict(buildId=manifests[0]['buildId'], createdAtUtc=stamp, baseCommit=revision,
                 scope='Registered historical and current results plus a source snapshot. Known failed/unverified gates remain explicit. Raw paths and bytes are preserved; runtime Player copies and reference/ are excluded.',
                 buildTimeOverlays=overlay_notes,
                 files=[dict(path=p.relative_to(ROOT).as_posix(), sha256=hashlib.sha256(overlays[p]).hexdigest() if p in overlays else digest(p), bytes=len(overlays[p]) if p in overlays else p.stat().st_size)
                        for p in sorted(files)],
                 trackedDiffSha256=hashlib.sha256(diff).hexdigest())
    with zipfile.ZipFile(temporary, 'w', zipfile.ZIP_DEFLATED, compresslevel=6) as bundle:
        for path in sorted(files):
            if path in overlays:
                bundle.writestr(path.relative_to(ROOT).as_posix(), overlays[path])
            else:
                bundle.write(path, path.relative_to(ROOT).as_posix())
        bundle.writestr('EvidenceIndex.json', json.dumps(index, ensure_ascii=False, indent=2))
        bundle.writestr('working-tree-tracked.patch', diff)
    with zipfile.ZipFile(temporary) as bundle:
        if bundle.testzip() is not None:
            raise RuntimeError('Evidence archive CRC failure')
    temporary.replace(archive)
    checksum = f'{digest(archive)}  {archive.name}'
    (OUTPUT / f'{archive.name}.sha256').write_text(checksum + '\n', encoding='utf-8')
    print(checksum)
    print(f'{len(files)} files; {archive.stat().st_size} bytes')


if __name__ == '__main__':
    main()
