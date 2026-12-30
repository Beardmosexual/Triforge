#!/bin/bash
# The mods players have, as the catalogue publishes them, each unpacked in its folder: for the trials of a release.
#   bash tools/TestProbe/published-mods.sh OUT      (OUT/ID/..., the packages kept in local/published-mods and read again only when they change)
# Each package is checked against the catalogue's SHA-256 before it is unpacked.
R=$(cd "$(dirname "$0")/../.." && pwd); cd "$R" || exit 1
out=${1:?OUT}; kept=local/published-mods; mkdir -p "$kept" "$out"
curl -sSf -m 30 https://raw.githubusercontent.com/Lejiww/Triforge-mods/main/index.json -o "$kept/index.json" || { echo "STOP: the catalogue is not reachable"; exit 1; }
python -X utf8 - "$kept/index.json" "$kept" "$out" <<'PY' || exit 1
import hashlib, json, os, shutil, sys, urllib.request, zipfile
index, kept, out = sys.argv[1:]
mods = json.load(open(index, encoding='utf-8-sig'))['mods']
for m in mods:
    v = m['versions'][0]
    f = f"{kept}/{m['id']}-{v['version']}.tfmod"
    if not (os.path.exists(f) and hashlib.sha256(open(f, 'rb').read()).hexdigest() == v['sha256']):
        data = urllib.request.urlopen(v['url'], timeout=60).read()
        if hashlib.sha256(data).hexdigest() != v['sha256']:
            sys.exit(f"STOP: {m['id']} {v['version']} is not the file the catalogue names")
        open(f, 'wb').write(data)
    to = f"{out}/{m['id']}"
    shutil.rmtree(to, ignore_errors=True)
    with zipfile.ZipFile(f) as z:
        for n in z.namelist():
            if n.startswith('/') or '..' in n.split('/') or ':' in n:
                sys.exit(f"STOP: {m['id']} holds a file outside its folder: {n}")
        z.extractall(to)
print(f"{len(mods)} mods: " + ', '.join(f"{m['id']} {m['versions'][0]['version']}" for m in mods))
PY
