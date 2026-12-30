import os
import sys
import zipfile

def add_tree(zf, src, arc_prefix):
    for root, dirs, files in os.walk(src):
        dirs.sort()
        files.sort()
        for name in files:
            full = os.path.join(root, name)
            rel = os.path.relpath(full, src).replace(os.sep, '/')
            zf.write(full, arc_prefix + '/' + rel)

def main():
    app, out = sys.argv[1], sys.argv[2]
    if os.path.exists(out):
        os.remove(out)
    with zipfile.ZipFile(out, 'w', zipfile.ZIP_DEFLATED, compresslevel=9) as zf:
        zf.write(os.path.join(app, '天工工作台.exe'), 'app/天工工作台.exe')
        zf.write(os.path.join(app, '使用说明.md'), 'app/使用说明.md')
        add_tree(zf, os.path.join(app, '脚本库'), 'app/脚本库')
    with zipfile.ZipFile(out) as zf:
        print('entries=%d bytes=%d' % (len(zf.namelist()), os.path.getsize(out)))

if __name__ == '__main__':
    main()
