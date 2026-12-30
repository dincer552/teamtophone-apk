"""Adds classes.dex into the APK produced by aapt2 link (pure stdlib zip handling)."""
import sys
import zipfile


def main():
    base_apk, dex, out_apk = sys.argv[1], sys.argv[2], sys.argv[3]
    with zipfile.ZipFile(base_apk, 'r') as zin, zipfile.ZipFile(out_apk, 'w') as zout:
        for item in zin.infolist():
            data = zin.read(item.filename)
            zi = zipfile.ZipInfo(item.filename, date_time=item.date_time)
            zi.compress_type = item.compress_type
            zi.external_attr = item.external_attr
            zout.writestr(zi, data)
        with open(dex, 'rb') as f:
            dexdata = f.read()
        zi = zipfile.ZipInfo('classes.dex', date_time=(2026, 1, 1, 0, 0, 0))
        zi.compress_type = zipfile.ZIP_DEFLATED
        zout.writestr(zi, dexdata)


if __name__ == '__main__':
    main()
