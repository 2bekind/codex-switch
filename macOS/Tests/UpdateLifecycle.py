# The contents of this file are subject to the Common Public Attribution License Version 1.0 (the “License”); you may not use this file except in compliance with the License. You may obtain a copy of the License at https://opensource.org/license/cpal-1.0. The License is based on the Mozilla Public License Version 1.1 but Sections 14 and 15 have been added to cover use of software over a computer network and provide for limited attribution for the Original Developer. In addition, Exhibit A has been modified to be consistent with Exhibit B.
# Software distributed under the License is distributed on an “AS IS” basis, WITHOUT WARRANTY OF ANY KIND, either express or implied. See the License for the specific language governing rights and limitations under the License.
# The Original Code is Codex Switch.
# 
# The Initial Developer of the Original Code is swix. All portions of the code written by swix are Copyright (c) 2026. All Rights Reserved.

import hashlib
import json
import pathlib
import plistlib
import shutil
import subprocess
import tempfile
import time
import uuid

source = pathlib.Path('build/Codex Switch.app').resolve()
with (source / 'Contents/Info.plist').open('rb') as stream:
    release_version = plistlib.load(stream)['CFBundleShortVersionString']
major, minor, patch = map(int, release_version.split('.'))
previous_version = '1.10.0' if patch == 0 else f'{major}.{minor}.{patch - 1}'
root = pathlib.Path(tempfile.mkdtemp(prefix='codex-switch-update-')).resolve()
staging = pathlib.Path.home() / 'Library/Application Support/Codex Switch/updates'

def run(*args):
    subprocess.run(args, check=True, stdout=subprocess.DEVNULL)

def stop(app):
    processes = subprocess.check_output(['ps', '-axo', 'pid=,comm='], text=True)
    executable = str(app / 'Contents/MacOS/Codex Switch')
    for line in processes.splitlines():
        parts = line.strip().split(None, 1)
        if len(parts) == 2 and parts[1] == executable:
            subprocess.run(['kill', parts[0]], check=False)

try:
    for kind in ['success', 'rollback']:
        case = root / kind
        case.mkdir()
        target = case / 'Codex Switch.app'
        incoming = case / 'incoming/Codex Switch.app'
        shutil.copytree(source, target)
        shutil.copytree(source, incoming)
        installed_info = target / 'Contents/Info.plist'
        with installed_info.open('rb') as stream:
            installed_metadata = plistlib.load(stream)
        installed_metadata['CFBundleVersion'] = installed_metadata['CFBundleShortVersionString'] = previous_version
        with installed_info.open('wb') as stream:
            plistlib.dump(installed_metadata, stream)
        run('codesign', '--force', '--sign', '-', str(target))
        info = incoming / 'Contents/Info.plist'
        with info.open('rb') as stream:
            metadata = plistlib.load(stream)
        metadata['CFBundleVersion'] = metadata['CFBundleShortVersionString'] = release_version
        with info.open('wb') as stream:
            plistlib.dump(metadata, stream)
        run('codesign', '--force', '--sign', '-', str(incoming))
        folder = staging / str(uuid.uuid4()).upper()
        folder.mkdir(parents=True, mode=0o700)
        archive = folder / 'package.zip'
        run('ditto', '-c', '-k', '--sequesterRsrc', '--keepParent', str(incoming), str(archive))
        package = {'version': release_version, 'url': f'https://github.com/2bekind/codex-switch/releases/download/v{release_version}/Codex.Switch.macOS.zip', 'digest': hashlib.sha256(archive.read_bytes()).hexdigest(), 'size': archive.stat().st_size}
        (folder / 'fixture.json').write_text(json.dumps(package))
        preserved = folder / 'preserved-data'
        preserved.write_text('account-fixture')
        if kind == 'rollback':
            (folder / 'test-failure').touch()
        run('open', '-n', str(target), '--args', '--ui-smoke', '--update-host', str(folder))
        marker = folder / ('complete' if kind == 'success' else 'rolled-back')
        deadline = time.monotonic() + 80
        while not marker.exists() and time.monotonic() < deadline:
            time.sleep(0.25)
        failure = (folder / 'host-failure').read_text() if (folder / 'host-failure').exists() else ''
        assert marker.exists(), f'{kind}: missing update lifecycle marker; files={[p.name for p in folder.iterdir()]}; {failure}'
        with (target / 'Contents/Info.plist').open('rb') as stream:
            actual = plistlib.load(stream)['CFBundleShortVersionString']
        expected = release_version if kind == 'success' else previous_version
        assert actual == expected, f'{kind}: {actual} != {expected}'
        assert preserved.read_text() == 'account-fixture'
        print(f'PASS: macOS {kind}, application launch and preserved data', flush=True)
        stop(target)
finally:
    for kind in ['success', 'rollback']:
        stop(root / kind / 'Codex Switch.app')
    shutil.rmtree(root)
