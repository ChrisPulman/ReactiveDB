# Copyright (c) 2019-2026 Chris Pulman and contributors. MIT licensed.
"""PyArrow 23.0.0 fixture; retain a child replacement but omit its parent update."""
import sys, pathlib, struct
import hashlib
import pyarrow as pa
assert pa.__version__ == '23.0.0'
out = pathlib.Path(sys.argv[1]) if len(sys.argv) > 1 else pathlib.Path(__file__).parent
def batch(word):
    child=pa.DictionaryArray.from_arrays(pa.array([0], type=pa.int8()), pa.array([word]))
    values=pa.ListArray.from_arrays(pa.array([0,1], type=pa.int32()), child)
    parent=pa.DictionaryArray.from_arrays(pa.array([0], type=pa.int8()), values)
    return pa.record_batch([parent],names=['v'])
a=batch('red'); b=batch('gold')
sink=pa.BufferOutputStream()
with pa.ipc.new_stream(sink,a.schema) as writer:
    writer.write_batch(a); writer.write_batch(b)
messages=list(pa.ipc.MessageReader.open_stream(sink.getvalue()))
def dictionary_id(m):
    d=m.metadata.to_pybytes()
    root=struct.unpack_from('<I',d)[0]
    vt=root-struct.unpack_from('<i',d,root)[0]
    slot=struct.unpack_from('<H',d,vt+8)[0]
    p=root+slot
    header=p+struct.unpack_from('<I',d,p)[0]
    hvt=header-struct.unpack_from('<i',d,header)[0]
    ids=struct.unpack_from('<H',d,hvt+4)[0]
    return struct.unpack_from('<q',d,header+ids)[0] if ids else 0
print([(m.type,dictionary_id(m) if m.type=='dictionary' else None) for m in messages])
# Writer orders child dictionary before parent; keep only the child replacement.
seen=0; retained=[]
for m in messages:
    if m.type=='dictionary':
        seen+=1
        if seen==4: continue
    retained.append(m.serialize().to_pybytes())
data=b''.join(retained)+struct.pack('<ii',-1,0)
path=out/'nested-child-only-replacement.arrows';path.write_bytes(data)
reader=pa.ipc.open_stream(data)
first=reader.read_next_batch(); original=first.to_pylist()
second=reader.read_next_batch()
print('first original',original,'second',second.to_pylist(),'first afterwards',first.to_pylist())
assert original == [{'v': ['red']}]
assert second.to_pylist() == [{'v': ['gold']}]
assert original == [{'v': ['red']}]
print(len(data), hashlib.sha256(data).hexdigest())
