"""Build an offline client bundle. Use the official software ZIP for pinned dependencies only."""
from hashlib import sha256
from io import BytesIO
from pathlib import Path
import struct
import sys
from zipfile import ZIP_DEFLATED, ZipFile

BASE = 'f42d01f1e64669bd27e0201a72df44468255b6e23db373dc61c003195071807d'
ROOT = Path(__file__).resolve().parent
VERSION = '0.1.9'
LUA = 'ue4ss/Mods/YijianAudition/Scripts/main.lua'
INI = 'ue4ss/UE4SS-settings.ini'
EXTERNAL = {
    'dwmapi.dll', 'ue4ss/UE4SS.dll', 'ue4ss/Mods/mods.txt', 'ue4ss/LICENSE',
    'ue4ss/Mods/YijianAudition/LICENSE-CODE.txt', 'YijianVoice/opus.dll',
    'YijianVoice/LICENSE-OPUS.txt',
}


def digest(data):
    return sha256(data).hexdigest()


def runtime(path):
    # Never run the downloaded manager. The pinned release contains a length-prefixed
    # ZIP in the compiled .NET resources. No paths from it are extracted to disk.
    if path.stat().st_size != 14496607:
        raise ValueError('Expected the official v0.1.9 software ZIP')
    data = path.read_bytes()
    if digest(data) != BASE:
        raise ValueError('Software ZIP digest mismatch')
    with ZipFile(BytesIO(data)) as archive:
        image = archive.read('逸剑配音管理器.exe')
    pos = image.index(b'PK\x03\x04')
    length, = struct.unpack_from('<I', image, pos - 4)
    return ZipFile(BytesIO(image[pos:pos + length]))


def build(path):
    files = {}
    with runtime(path) as base:
        for tier, core in [('standard', 'STD.core'), ('lossless', 'HD.core')]:
            files[core] = base.read(core)
            for profile in ['normal', 'manual']:
                suffix = f'{profile}-{tier}'
                for tag in ('0.1.7', '0.1.8'):
                    name = f'catalog/{tag}-{suffix}.tsv'
                    files[name] = base.read(name)
                parts = {
                    LUA: ROOT / 'bridge/main.lua',
                    INI: ROOT / 'bridge/UE4SS-settings.ini',
                    'YijianVoice/Player.exe': ROOT / 'player' / suffix / 'Player.exe',
                    'YijianVoice/Settings.exe': ROOT / 'settings' / profile / 'Settings.exe',
                }
                rows = []
                for line in files[core].decode('utf-8-sig').splitlines():
                    checksum, size, key = line.split('\t')
                    if key in EXTERNAL:
                        blob = base.read('payload/' + checksum)
                        if digest(blob) != checksum or len(blob) != int(size):
                            raise ValueError('Dependency mismatch: ' + key)
                    elif key in parts:
                        blob = parts.pop(key).read_bytes()
                    elif key.endswith(('Qingxu110.tsv', 'guard.tsv', 'routes.tsv')):
                        continue
                    else:
                        raise ValueError('Unrecognized component: ' + key)
                    checksum = digest(blob)
                    files['payload/' + checksum] = blob
                    rows.append(f'{checksum}\t{len(blob)}\t{key}\n')
                if parts:
                    raise ValueError('Missing component entries')
                files[f'catalog/{VERSION}-{suffix}.tsv'] = ''.join(sorted(rows)).encode()
    output = ROOT.parent / 'out' / 'software.bin'
    output.parent.mkdir(exist_ok=True)
    with ZipFile(output, 'w', compression=ZIP_DEFLATED, compresslevel=6) as archive:
        for name, payload in files.items():
            archive.writestr(name, payload)
    print('Built', output, 'with', len(files), 'components and verification records.')


if __name__ == '__main__':
    build(Path(sys.argv[1]))
