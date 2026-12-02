"""Package a reviewed stage and smoke-test the extracted ZIP without touching a phone."""
import hashlib
import os
import plistlib
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile
import zipfile

stage, target = [Path(item).resolve() for item in sys.argv[1:]]
if target.exists():
    raise SystemExit(f'Refusing to replace {target}')
engine_hash = '006fa02db5ba82277c58f8f20dd48c392f48fb9439ccc9a3d8c5c4a954d1a2bd'

def sha(file):
    with file.open('rb') as handle:
        return hashlib.file_digest(handle, 'sha256').hexdigest()

with tempfile.TemporaryDirectory(prefix='portable-check-', dir=stage.parent) as work:
    work = Path(work)
    archive = work / target.name
    files = {item.relative_to(stage).as_posix(): sha(item) for item in sorted(stage.rglob('*')) if item.is_file()}
    with zipfile.ZipFile(archive, 'w', zipfile.ZIP_DEFLATED, compresslevel=6) as out:
        for name in files:
            out.write(stage / name, name)
    run_dir = work / 'Extracted portable – جهاز'
    with zipfile.ZipFile(archive) as source:
        if source.testzip() is not None or set(source.namelist()) != set(files):
            raise SystemExit('ZIP CRC or inventory mismatch')
        source.extractall(run_dir)
    for name, digest in files.items():
        if sha(run_dir / name) != digest:
            raise SystemExit(f'Extracted file hash mismatch: {name}')
    if sha(run_dir / 'engine' / 'idevicerestore.exe') != engine_hash:
        raise SystemExit('Extracted native engine is not the reviewed engine')

    env = {k: v for k, v in os.environ.items() if not k.upper().startswith(('PYTHON', 'DOTNET', 'COREHOST', 'STORAGE_RECOVERY_'))}
    env['PATH'] = str(Path(os.environ['SystemRoot']) / 'System32')
    env['DOTNET_ROOT'] = str(work / 'no-system-runtime')

    def run(file, *args):
        result = subprocess.run([run_dir / file, *args], cwd=run_dir, env=env,
                                capture_output=True, timeout=25, check=True, text=True)
        return result.stdout.strip()

    run('StorageRecovery.exe', '--ui-smoke')
    print('PASS: published WinForms window opens from the ZIP with restricted PATH')
    for file, prefix in [('engine/idevicerestore.exe', 'idevicerestore 1.0.0-276-g60192e9-dirty'),
                         ('engine/irecovery.exe', 'irecovery '), ('python/python.exe', 'Python 3.13.12')]:
        output = run(file, '--version')
        if not output.startswith(prefix):
            raise SystemExit(f'Unexpected version from {file}: {output}')
        print(output)
    ipsw = work / 'fixture – جهاز.ipsw'
    log = work / 'fixture log.txt'
    with zipfile.ZipFile(ipsw, 'w') as sample:
        sample.writestr('BuildManifest.plist', plistlib.dumps({'BuildIdentities': [{'Info': {
            'RestoreBehavior': 'Update', 'Cryptex1,SystemOSSize': 5752, 'DeviceClass': 'test'}}]}))
    log.write_text('Size of Cryptex1,SystemOS is 5752 MB\nSpaceNeededForRestore: 6040 MB ContainerFreeSpace: 6634 MB\n')
    for expected, args in [(6500, ()), (6496, ('--log', log))]:
        output = run('python/python.exe', run_dir / 'tools' / 'suggest_cryptex_size.py', ipsw, *args)
        if output.splitlines()[-1] != f'IDEVICERESTORE_CRYPTEX_SIZE_MIB={expected}':
            raise SystemExit(output)
    print('PASS: bundled original sizing helper, with and without a log')
    print(f'PASS: ZIP inventory, CRC and extracted SHA-256 for {len(files)} files')
    target.parent.mkdir(parents=True, exist_ok=True)
    shutil.move(archive, target)
    digest = sha(target)
    target.with_suffix(target.suffix + '.sha256').write_text(f'{digest} *{target.name}\n', encoding='ascii', newline='\n')
    print(f'{target.stat().st_size} bytes; SHA-256 {digest}')
