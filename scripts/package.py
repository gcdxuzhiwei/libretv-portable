import hashlib
import json
from pathlib import Path
import shutil
import subprocess
import tarfile
from tempfile import TemporaryDirectory
from zipfile import ZIP_DEFLATED, ZIP_STORED, ZipFile


PROJECT = Path(__file__).resolve().parents[1]
BUILD = PROJECT / '.build'
DOWNLOADS = BUILD / 'downloads'
NODE_DIRECTORY = 'node-v22.23.1-win-x64'
RELEASE = 'https://github.com/LibreSpark/LibreTV/releases/download/v2.24.3'


def digest(path):
    with path.open('rb') as binary:
        return hashlib.file_digest(binary, 'sha256').hexdigest()


def download(name, url, expected_sha256):
    path = DOWNLOADS / name
    if path.is_file() and digest(path) == expected_sha256:
        return path

    temporary = path.with_name(path.name + '.part')
    try:
        subprocess.run([
            'curl.exe', '--location', '--fail', '--silent', '--show-error', '--retry', '2',
            '--connect-timeout', '10', '--max-time', '180', '--output', str(temporary), url,
        ], check=True)
        if digest(temporary) != expected_sha256:
            raise ValueError(f'SHA-256 mismatch for {name}')
        temporary.replace(path)
    finally:
        temporary.unlink(missing_ok=True)
    return path


def main():
    DOWNLOADS.mkdir(parents=True, exist_ok=True)
    node_zip = download(
        NODE_DIRECTORY + '.zip', f'https://nodejs.org/dist/v22.23.1/{NODE_DIRECTORY}.zip',
        '7df0bc9375723f4a86b3aa1b7cc73342423d9677a8df4538aca31a049e309c29',
    )
    app_tar = download(
        'libretv-2.24.3-standalone.tar.gz', f'{RELEASE}/libretv-2.24.3-standalone.tar.gz',
        'cb28749f377a72bea33023511641cc3267587edadc6dc3ab4cc89ea73f67d5e0',
    )
    source_zip = download(
        'LibreTV-v2.24.3-source.zip', 'https://codeload.github.com/LibreSpark/LibreTV/zip/refs/tags/v2.24.3',
        '57d094304921725b4d5fb899b000571f4fa74721b51ec1b70ef574cbd80bc458',
    )
    presets = json.loads((PROJECT / 'config' / 'sources.json').read_text(encoding='utf-8'))
    payload = BUILD / 'portable.zip'

    with TemporaryDirectory(prefix='stage-', dir=BUILD) as directory:
        stage = Path(directory)
        app = stage / 'app'
        licenses = stage / 'licenses'
        app.mkdir()
        licenses.mkdir()
        with tarfile.open(app_tar, 'r:gz') as archive:
            archive.extractall(app, filter='data')
        with ZipFile(node_zip) as archive:
            for name, target in [('node.exe', stage / 'node.exe'), ('LICENSE', licenses / 'Node.js-LICENSE.txt')]:
                with archive.open(f'{NODE_DIRECTORY}/{name}') as source, target.open('wb') as destination:
                    shutil.copyfileobj(source, destination)
        with ZipFile(source_zip) as archive:
            (licenses / 'LibreTV-LICENSE.txt').write_bytes(archive.read('LibreTV-2.24.3/LICENSE'))

        for name in ['libretv-portable-entry.mjs', 'local-login.mjs']:
            shutil.copyfile(PROJECT / 'src' / name, stage / name)
        (stage / 'sources.json').write_text(json.dumps(presets, ensure_ascii=False), encoding='utf-8')

        with ZipFile(payload, 'w', compression=ZIP_DEFLATED, compresslevel=5, strict_timestamps=False) as archive:
            for path in sorted(stage.rglob('*')):
                if path.is_file():
                    archive.write(path, path.relative_to(stage).as_posix())
            archive.write(source_zip, 'licenses/LibreTV-v2.24.3-source.zip', compress_type=ZIP_STORED)

    (BUILD / 'portable.id').write_text(digest(payload), encoding='ascii')


if __name__ == '__main__':
    main()
