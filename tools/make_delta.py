"""python tools/make_delta.py previous.exe new.exe 5.0.1 output-directory"""
import hashlib, pathlib, re, struct, sys

def blocks(data):
    start = 0
    while start < len(data):
        i = data.find(b'\0\0', start + 4096, start + 524288)
        end = i + 2 if i >= 0 else min(start + 524288, len(data))
        yield start, end, hashlib.sha256(data[start:end]).digest()
        start = end

def create(old, new, version, folder):
    if not re.fullmatch(r'\d+\.\d+\.\d+', version): raise ValueError(version)
    lookup = {key: pos for pos, _, key in blocks(old)}
    target = pathlib.Path(folder) / f'from-{version}.sld'
    with target.open('wb') as out:
        out.write(b'SLD1' + hashlib.sha256(old).digest())
        pending = 0
        for i,j,key in blocks(new):
            pos = lookup.get(key)
            if pos is None or old[pos:pos+j-i] != new[i:j]: continue
            if pending < i:
                out.write(struct.pack('<ii',-1,i-pending))
                out.write(new[pending:i])
            out.write(struct.pack('<ii',pos,j-i))
            pending = j
        if pending < len(new):
            out.write(struct.pack('<ii',-1,len(new)-pending))
            out.write(new[pending:])
    print(target, target.stat().st_size, 'bytes of', len(new))

if __name__ == '__main__':
    create(*(pathlib.Path(a).read_bytes() for a in sys.argv[1:3]), *sys.argv[3:])
