"""Publish one self-extracting Windows x64 EXE from a reviewed portable stage."""
import hashlib
import os
from pathlib import Path
import plistlib
import shutil
import subprocess
import sys
import tempfile
import zipfile

stage, target = (Path(arg).resolve() for arg in sys.argv[1:])
if target.name != 'iPhoneRecovery.exe' or target.exists():
    raise SystemExit('Choose a new output path named iPhoneRecovery.exe')
project = Path(__file__).with_name('StorageRecovery.csproj').resolve()
roots = ('engine', 'python', 'tools', 'licenses', 'native-sources', 'README.md')
if not all((stage / name).exists() for name in roots):
    raise SystemExit('Run stage_portable.py to prepare the portable stage first')


def sha(path):
    with path.open('rb') as handle:
        return hashlib.file_digest(handle, 'sha256').hexdigest()


with tempfile.TemporaryDirectory(prefix='single-exe-', dir=stage.parent) as folder:
    work = Path(folder)
    payload = work / 'payload.zip'
    files = [p for p in sorted(stage.rglob('*')) if p.is_file() and p.relative_to(stage).parts[0] in roots]
    with zipfile.ZipFile(payload, 'w', zipfile.ZIP_DEFLATED) as archive:
        for path in files:
            archive.write(path, path.relative_to(stage).as_posix())
    output = work / 'EXE only – جهاز'
    subprocess.run(['dotnet', 'publish', project, '-c', 'Release', '-r', 'win-x64', '--self-contained', 'true',
                    '-o', output, '-p:DebugType=None', f'-p:PortablePayload={payload}'], check=True)
    exe = output / target.name
    if set(output.iterdir()) != {exe}:
        raise SystemExit('Publish output is not exactly one EXE')

    env = {k: v for k, v in os.environ.items() if not k.upper().startswith(('PYTHON', 'DOTNET', 'COREHOST', 'STORAGE_RECOVERY_'))}
    env['PATH'] = str(Path(os.environ['SystemRoot']) / 'System32')
    env['DOTNET_ROOT'] = str(work / 'no-system-runtime')
    env['DOTNET_BUNDLE_EXTRACT_BASE_DIR'] = str(work / 'dotnet extract')
    runtime = Path(os.environ['LOCALAPPDATA']) / 'iPhoneRecovery' / 'Runtime' / sha(payload).upper()

    def run(program, *args, cwd=output):
        return subprocess.run([program, *args], cwd=cwd, env=env, capture_output=True, text=True,
                              check=True, timeout=35).stdout.strip()

    run(exe, '--ui-smoke')
    run(exe, '--ui-smoke')
    for original in files:
        if sha(runtime / original.relative_to(stage)) != sha(original):
            raise SystemExit(f'Extracted file mismatch: {original.relative_to(stage)}')
    if set(output.iterdir()) != {exe}:
        raise SystemExit('The application wrote sidecar files next to the EXE')
    print(f'PASS: fresh and repeat launch, About dialog, and {len(files)} extracted payload files')

    for program, prefix in [('idevicerestore.exe', 'idevicerestore '), ('irecovery.exe', 'irecovery ')]:
        if not run(runtime / 'engine' / program, '--version', cwd=runtime).startswith(prefix):
            raise SystemExit(f'Unexpected version output: {program}')
    ipsw = work / 'fixture (no device).ipsw'
    with zipfile.ZipFile(ipsw, 'w') as archive:
        archive.writestr('BuildManifest.plist', plistlib.dumps({'BuildIdentities': [{'Info': {
            'RestoreBehavior': 'Update', 'Cryptex1,SystemOSSize': 5752, 'DeviceClass': 'test'}}]}))
    result = run(runtime / 'python' / 'python.exe', runtime / 'tools' / 'suggest_cryptex_size.py', ipsw, cwd=runtime)
    if result.splitlines()[-1] != 'IDEVICERESTORE_CRYPTEX_SIZE_MIB=6500':
        raise SystemExit(result)
    print('PASS: bundled native tools and original sizing helper under restricted PATH')
    target.parent.mkdir(parents=True, exist_ok=True)
    with exe.open('rb') as source, target.open('xb') as dest:
        shutil.copyfileobj(source, dest)
    if sha(exe) != sha(target):
        raise SystemExit('Delivered EXE digest does not match the tested EXE')
    print(f'{target}: {target.stat().st_size} bytes; SHA-256 {sha(target)}')
