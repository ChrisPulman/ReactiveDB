# Copyright (c) 2019-2026 Chris Pulman and contributors. MIT licensed.
"""Generate independent IPC evidence with Apache PyArrow 23.0.0.

Run with Python 3.12 and pyarrow==23.0.0. No ReactiveDB code is imported.
The optional first argument is the output directory (default: script directory).
"""
import hashlib
import pathlib
import sys
import pyarrow as pa

output = pathlib.Path(sys.argv[1]) if len(sys.argv) > 1 else pathlib.Path(__file__).parent
assert pa.__version__ == "23.0.0"

def dictionary(values, indices):
    return pa.DictionaryArray.from_arrays(pa.array(indices, type=pa.int8()), values)

def batch(words):
    child = dictionary(pa.array(words), [0, 1, None])
    struct = pa.StructArray.from_arrays([child], names=["label"])
    lists = pa.ListArray.from_arrays(pa.array([0, 2, 2, 3], type=pa.int32()), child)
    maps = pa.MapArray.from_arrays(pa.array([0, 2, 2, 3], type=pa.int32()), pa.array(["a", "b", "c"]), child)
    # Parent dictionaries have recursive values containing their own dictionary.
    return pa.record_batch([struct, lists, maps, dictionary(struct, [1, 0, None]),
                            dictionary(lists, [1, 0, None]), dictionary(maps, [1, 0, None])],
                           names=["s", "l", "m", "ds", "dl", "dm"])

first = batch(["red", "blue"])
for suffix in ["arrows", "arrow"]:
    path = output / ("nested-dictionary." + suffix)
    factory = pa.ipc.new_stream if suffix == "arrows" else pa.ipc.new_file
    with factory(path, first.schema) as writer:
        writer.write_batch(first)

# Changes preserve nested dictionary ancestry while exercising updates at child ids.
for name, words, deltas in [("delta", ["red", "blue", "green"], True),
                            ("replacement", ["gold", "silver"], False)]:
    path = output / ("nested-dictionary-" + name + ".arrows")
    options = pa.ipc.IpcWriteOptions(emit_dictionary_deltas=deltas)
    with pa.ipc.new_stream(path, first.schema, options=options) as writer:
        writer.write_batch(first)
        writer.write_batch(batch(words))

for path in sorted(output.glob("nested-dictionary*.arrow*")):
    # Validate generated data independently before recording provenance.
    reader = pa.ipc.open_file(path) if path.suffix == ".arrow" else pa.ipc.open_stream(path)
    table = reader.read_all()
    assert table.num_rows == (6 if "-delta" in path.name or "-replacement" in path.name else 3)
    data = path.read_bytes()
    print(f"| `{path.name}` | {len(data)} | `{hashlib.sha256(data).hexdigest()}` |")
