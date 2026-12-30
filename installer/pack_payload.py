"""Pack the installer payload into a reproducible zip.

Every entry is stored uncompressed (ZIP_STORED) with a fixed DOS timestamp and
fixed attributes so the bytes do not depend on the local timezone, file mtimes,
zlib version or Python version. The payload is small, so storing it keeps the
installer build byte-for-byte reproducible on any machine.
"""
import os
import sys
import zipfile

FIXED_DATE = (1980, 1, 1, 0, 0, 0)


def add_entry(zf, full, arcname):
    zi = zipfile.ZipInfo(arcname, FIXED_DATE)
    zi.compress_type = zipfile.ZIP_STORED
    zi.create_system = 0          # MS-DOS attributes, same on every platform
    zi.external_attr = 0x20       # archive attribute only
    with open(full, 'rb') as f:
        data = f.read()
    zf.writestr(zi, data)


def main():
    if len(sys.argv) != 3:
        raise SystemExit('usage: pack_payload.py <stage_app_dir> <output.zip>')
    app, out = sys.argv[1], sys.argv[2]
    if os.path.exists(out):
        os.remove(out)

    entries = [
        (os.path.join(app, '天工工作台.exe'), 'app/天工工作台.exe'),
        (os.path.join(app, '使用说明.md'), 'app/使用说明.md'),
    ]
    scripts_root = os.path.join(app, '脚本库')
    script_entries = []
    for root, dirs, files in os.walk(scripts_root):
        dirs.sort()
        files.sort()
        for name in files:
            full = os.path.join(root, name)
            rel = os.path.relpath(full, scripts_root).replace(os.sep, '/')
            script_entries.append((full, 'app/脚本库/' + rel))
    script_entries.sort(key=lambda item: item[1])
    entries.extend(script_entries)

    with zipfile.ZipFile(out, 'w') as zf:
        for full, arcname in entries:
            add_entry(zf, full, arcname)

    with zipfile.ZipFile(out) as zf:
        names = zf.namelist()
        if len(names) != len(entries):
            raise SystemExit('unexpected entry count in payload zip')
    print('entries=%d bytes=%d' % (len(entries), os.path.getsize(out)))


if __name__ == '__main__':
    main()
