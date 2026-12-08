"""Build the SFD text extension and a source-only distribution. Python stdlib only."""
from pathlib import Path
import hashlib
import json
import re
import zipfile

ROOT = Path(__file__).resolve().parents[1]
source = (ROOT / 'src/Afterlife.cs').read_text(encoding='utf-8')
if re.search(r'^\s*(using\s|namespace\s|public\s+(partial\s+)?class\s+GameScript)', source, re.M):
    raise SystemExit('SFD receives members only, not a wrapper or using directives.')
required = ['Game.Events.StartUpdateCallback(', 'Game.Events.StartUserMessageCallback(',
            'Game.Events.StartPlayerKeyInputCallback(', 'public void OnStartup()',
            'public void AfterStartup()', 'public void OnShutdown()']
for marker in required:
    if marker not in source:
        raise SystemExit(f'Missing expected entry point: {marker}')

header = '''/*
* name: Afterlife
* author: Afterlife project
* description: Dead players duel or train while the real Versus round continues. /guide
* mapmodes: versus
*/
// AFTERLIFE, v0.1.0; in-game smoke test required.
'''
dist = ROOT / 'dist'
dist.mkdir(exist_ok=True)
installed = dist / 'Afterlife.txt'
installed.write_text(header + source, encoding='utf-8', newline='\n')
manifest = {
    'name': 'afterlife-sfd', 'version': '0.1.0',
    'target': 'SFD 1.6.x, ordinary Versus, separate clients',
    'source_sha256': hashlib.sha256(source.encode()).hexdigest(),
    'extension_sha256': hashlib.sha256(installed.read_bytes()).hexdigest(),
    'in_game_verified': False,
}
(dist / 'manifest.json').write_text(json.dumps(manifest, indent=2) + '\n', encoding='utf-8')
archive = ROOT.parent / 'Afterlife.zip'
allowed_roots = {'src', 'dist', 'tools', 'tests', 'docs'}
allowed_root_files = {'README.md', 'README.ru.md', 'INSTALL.cmd', '.gitignore', 'VALIDATION.md'}
with zipfile.ZipFile(archive, 'w', compression=zipfile.ZIP_DEFLATED) as z:
    for path in sorted(ROOT.rglob('*')):
        rel = path.relative_to(ROOT)
        if not path.is_file() or any(p in {'bin', 'obj', '.git', 'generated', '__pycache__', 'backups'} for p in rel.parts):
            continue
        if rel.parts[0] not in allowed_roots and str(rel) not in allowed_root_files:
            continue
        if path.suffix.lower() in {'.dll', '.pdb', '.exe', '.zip'}:
            raise SystemExit(f'Disallowed binary in source distribution: {rel}')
        z.write(path, 'Afterlife/' + rel.as_posix())
with zipfile.ZipFile(archive) as z:
    assert z.testzip() is None
    assert 'Afterlife/dist/Afterlife.txt' in z.namelist()
    assert not any('/.git/' in n or n.lower().endswith('.dll') for n in z.namelist())
print(json.dumps({'archive': str(archive), 'bytes': archive.stat().st_size, **manifest}, indent=2))
