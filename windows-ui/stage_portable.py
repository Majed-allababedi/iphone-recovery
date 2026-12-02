"""Stage a local Windows x64 portable build; original executables are copied byte-for-byte."""
import hashlib
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import sys
import zipfile

root = Path(__file__).resolve().parents[1]
build = root / 'local-build'
mingw = build / 'msys64' / 'mingw64'
objdump = mingw / 'bin' / 'objdump.exe'
stage = Path(sys.argv[1]).resolve()
if stage.exists():
    raise SystemExit(f'Choose a fresh staging directory: {stage}')

python_zip = build / 'python-3.13.12-embed-amd64.zip'
expected = '76f238f606250c87c6beac75dccd35ee99070a13490555936abb6cb64ecce3d0'
if hashlib.sha256(python_zip.read_bytes()).hexdigest() != expected:
    raise SystemExit('Embedded Python archive does not match the pinned download')

names = {}
system = Path(os.environ['SystemRoot']) / 'System32'
search = [build / 'prefix' / 'bin', mingw / 'bin']

def collect(file):
    key = file.name.lower()
    if key in names:
        return
    names[key] = file
    report = subprocess.check_output([objdump, '-p', file], text=True)
    if 'pei-x86-64' not in report:
        raise SystemExit(f'Not a Windows x64 binary: {file}')
    for dll in re.findall(r'DLL Name:\s*([^\s]+)', report):
        local = next((p / dll for p in search if (p / dll).is_file()), None)
        if local is not None:
            collect(local)
        elif not dll.lower().startswith(('api-ms-win-', 'ext-ms-win-')) and not (system / dll).is_file():
            raise SystemExit(f'Unresolved native import {dll} from {file.name}')

engine_exe = build / 'patched' / 'bin' / 'idevicerestore.exe'
if hashlib.sha256(engine_exe.read_bytes()).hexdigest() != '006fa02db5ba82277c58f8f20dd48c392f48fb9439ccc9a3d8c5c4a954d1a2bd':
    raise SystemExit('Native update executable does not match the reviewed 3SENN build')
collect(engine_exe)
collect(build / 'prefix' / 'bin' / 'irecovery.exe')
subprocess.run(['dotnet', 'publish', str(root / 'windows-ui' / 'StorageRecovery.csproj'), '-c', 'Release',
                '-r', 'win-x64', '--self-contained', 'true', '-o', str(stage), '-p:DebugType=None'], check=True)
engine = stage / 'engine'
engine.mkdir()
for file in sorted(names.values()):
    shutil.copy2(file, engine / file.name)
with zipfile.ZipFile(python_zip) as source:
    source.extractall(stage / 'python')
(stage / 'tools').mkdir()
shutil.copy2(root / 'tools' / 'suggest_cryptex_size.py', stage / 'tools')
shutil.copy2(root / 'windows-ui' / 'PORTABLE-README.md', stage / 'README.md')
licenses = stage / 'licenses'
licenses.mkdir()
for name in ('Waqf-2.0-AR.txt', 'Waqf-2.0-EN.txt', '3SENN-CC0.txt'):
    shutil.copy2(root / 'licenses' / name, licenses / name)
shutil.copy2(root / 'patches' / 'LICENSE', licenses / '3SENN-patch.txt')
native_sources = stage / 'native-sources'
native_sources.mkdir()
for name in ('idevicerestore', 'libimobiledevice', 'libimobiledevice-glue', 'libirecovery', 'libplist', 'libtatsu', 'libusbmuxd'):
    repo = build / name
    rev = subprocess.check_output(['git', '-C', repo, 'rev-parse', 'HEAD'], text=True).strip()
    subprocess.run(['git', '-C', repo, 'archive', '--format=zip', f'--prefix={name}/',
                    '-o', str(native_sources / f'{name}-{rev}.zip'), rev], check=True)
    for file in repo.iterdir():
        if file.is_file() and file.name.lower().startswith(('license', 'copying', 'notice')):
            dest = licenses / name
            dest.mkdir(exist_ok=True)
            shutil.copy2(file, dest / file.name)
shutil.copytree(mingw / 'share' / 'licenses', licenses / 'msys2')
shutil.copy2(next((root / 'patches').glob('*.patch')), native_sources)
shutil.copy2(build / 'build-feasibility.sh', native_sources)
frameworks = json.loads((stage / 'StorageRecovery.runtimeconfig.json').read_text())['runtimeOptions']['includedFrameworks']
for fw in frameworks:
    package = fw['name'].lower() + '.runtime.win-x64'
    folder = Path(os.environ.get('NUGET_PACKAGES', Path.home() / '.nuget' / 'packages')) / package / fw['version']
    for file in folder.iterdir():
        if file.is_file() and file.name.upper().startswith(('LICENSE', 'THIRD-PARTY-NOTICES')):
            shutil.copy2(file, licenses / (package + '-' + file.name))
print(f'Staged {len(names)} native files at {stage}')
