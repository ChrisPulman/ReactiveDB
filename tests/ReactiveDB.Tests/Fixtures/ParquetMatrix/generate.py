"""Writes the independent Parquet fixtures in this directory with pyarrow. See PROVENANCE.md."""
import math
import pathlib
import struct
import sys

import pyarrow as pa
import pyarrow.parquet as pq

ROWS = 140
CODECS = {"none": "NONE", "snappy": "SNAPPY", "gzip": "GZIP", "brotli": "BROTLI", "zstd": "ZSTD", "lz4raw": "LZ4"}
ENCODINGS = {
    "PLAIN": ("bool", "int32", "int64", "float", "double", "text", "fixed"),
    "RLE_DICTIONARY": ("int32", "int64", "float", "double", "text", "fixed"),
    "DELTA_BINARY_PACKED": ("int32", "int64"),
    "DELTA_LENGTH_BYTE_ARRAY": ("text",),
    "DELTA_BYTE_ARRAY": ("text", "fixed"),
    "BYTE_STREAM_SPLIT": ("int32", "int64", "float", "double", "fixed"),
    "RLE": ("bool",),
}


def pick(first, second, third, rest):
    """Puts boundary values in the first three rows."""
    return [None if i % 7 == 3 else (first, second, third)[i] if i < 3 else rest(i) for i in range(ROWS)]


def columns():
    """Builds the values that ParquetMatrixFixtures.cs computes from the same formulas."""
    return {
        "bool": pa.array(pick(True, False, True, lambda i: i % 3 == 0), pa.bool_()),
        "int32": pa.array(pick(-(2**31), 2**31 - 1, 0, lambda i: (i % 50) * 7919 - 100000), pa.int32()),
        "int64": pa.array(pick(-(2**63), 2**63 - 1, 0, lambda i: (i % 50) * 7919000003 - 5), pa.int64()),
        "float": pa.array(pick(math.nan, -0.0, math.inf, lambda i: (i % 50) * 0.25 - 3), pa.float32()),
        "double": pa.array(pick(math.nan, -0.0, -math.inf, lambda i: (i % 50) * 0.125 - 3), pa.float64()),
        "text": pa.array(pick("", "caf\u00e9", "x" * 40, lambda i: f"item-{i % 50}"), pa.string()),
        "fixed": pa.array(pick(b"\0\0\0\0", b"\xff\xff\xff\xff", b"\0\1\2\3", lambda i: struct.pack(">i", i % 50)), pa.binary(4)),
    }


def nested():
    """Builds null, empty and populated lists with null elements."""
    return pa.array([None if i % 11 == 5 else [] if i % 11 == 6 else [i, None, -i] for i in range(ROWS)], pa.list_(pa.int64()))


def write(root):
    """Writes one file for each codec and page version, plus the older dictionary identifier."""
    source = columns()
    table = {f"{kind}_{name}": source[name] for kind, names in ENCODINGS.items() for name in names}
    encodings = {key: key.rsplit("_", 1)[0] for key in table if not key.startswith("RLE_DICTIONARY")}
    dictionary = [key for key in table if key.startswith("RLE_DICTIONARY")]
    table["nested"] = nested()
    encodings["nested.list.element"] = "DELTA_BINARY_PACKED"
    legacy = {f"PLAIN_DICTIONARY_{name}": source[name] for name in ("int32", "text", "double")}
    for label, codec in CODECS.items():
        for page in ("1.0", "2.0"):
            suffix = f"{label}-v{page[0]}.parquet"
            common = {"compression": codec, "data_page_version": page, "write_statistics": False, "store_schema": False}
            pq.write_table(pa.table(table), root / f"values-{suffix}", version="2.6", use_dictionary=dictionary, column_encoding=encodings, **common)
            pq.write_table(pa.table(legacy), root / f"dictionary-{suffix}", version="1.0", use_dictionary=True, **common)


def identified(name, kind, number, nullable=True):
    """Creates a field with a stable Parquet identifier."""
    return pa.field(name, kind, nullable, {b"PARQUET:field_id": str(number).encode()})


def write_identifiers(root):
    """Writes nested collections with field identifiers."""
    entry = pa.struct([identified("number", pa.int32(), 11), identified("label", pa.string(), 12)])
    schema = pa.schema([
        identified("items", pa.list_(pa.field("element", entry)), 10),
        identified("matrix", pa.list_(pa.field("element", pa.list_(identified("element", pa.int32(), 21)))), 20),
        identified("attributes", pa.map_(identified("key", pa.string(), 31, False), identified("value", pa.int32(), 32)), 30),
    ])
    rows = [
        {"items": None, "matrix": None, "attributes": None},
        {"items": [], "matrix": [], "attributes": []},
        {"items": [None, {"number": 7, "label": "seven"}], "matrix": [[1, None], [], None], "attributes": [("a", 1), ("b", 2)]},
    ]
    options = {"compression": "NONE", "use_dictionary": False, "write_statistics": False, "store_schema": False}
    pq.write_table(pa.Table.from_pylist(rows, schema), root / "identifiers.parquet", **options)
    repeated = pa.schema([identified("first", pa.int32(), 5), identified("second", pa.int32(), 5)])
    pq.write_table(pa.Table.from_pylist([{"first": 1, "second": 2}], repeated), root / "duplicate-identifiers.parquet", **options)


if __name__ == "__main__":
    target = pathlib.Path(sys.argv[1])
    write(target)
    write_identifiers(target)
