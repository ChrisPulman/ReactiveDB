"""Removes the first row group from alp_extended.zstd.parquet. Page bytes are copied unchanged. See PROVENANCE.md."""
import pathlib
import sys

BOOLEANS = (1, 2)
LIST, STRUCT = 9, 12


def varint(data, at):
    """Reads one unsigned variable-length integer."""
    value = shift = 0
    while True:
        byte = data[at]
        at += 1
        value |= (byte & 127) << shift
        shift += 7
        if byte < 128:
            return value, at


def encode(value):
    """Writes one unsigned variable-length integer."""
    out = bytearray()
    while value > 127:
        out.append(value & 127 | 128)
        value >>= 7
    out.append(value)
    return bytes(out)


def read(data, at, kind):
    """Reads one compact Thrift value. Integers become numbers and other scalars stay as raw bytes."""
    if kind in (4, 5, 6):
        value, at = varint(data, at)
        return (value >> 1) ^ -(value & 1), at
    if kind in (3, 7):
        size = 1 if kind == 3 else 8
        return data[at:at + size], at + size
    if kind == 8:
        size, start = varint(data, at)
        return data[start:start + size], start + size
    if kind == LIST:
        header = data[at]
        size, at = (header >> 4, at + 1) if header >> 4 < 15 else varint(data, at + 1)
        items = []
        for _ in range(size):
            if header & 15 in BOOLEANS:
                item, at = data[at:at + 1], at + 1
            else:
                item, at = read(data, at, header & 15)
            items.append(item)
        return (header & 15, items), at
    if kind != STRUCT:
        raise ValueError(f"Unexpected compact type {kind}.")
    fields, last = {}, 0
    while data[at]:
        header = data[at]
        at += 1
        if header >> 4:
            last += header >> 4
        else:
            value, at = varint(data, at)
            last = (value >> 1) ^ -(value & 1)
        if header & 15 in BOOLEANS:
            fields[last] = (header & 15, None)
        else:
            value, at = read(data, at, header & 15)
            fields[last] = (header & 15, value)
    return fields, at + 1


def write(value, kind):
    """Writes one compact Thrift value."""
    if kind in (4, 5, 6):
        return encode(value * 2 if value >= 0 else -value * 2 - 1)
    if kind in (3, 7):
        return value
    if kind == 8:
        return encode(len(value)) + value
    if kind == LIST:
        element, items = value
        head = bytes([len(items) << 4 | element]) if len(items) < 15 else bytes([240 | element]) + encode(len(items))
        return head + b"".join(item if element in BOOLEANS else write(item, element) for item in items)
    out, last = bytearray(), 0
    for key, (field, item) in sorted(value.items()):
        delta = key - last
        out += bytes([delta << 4 | field]) if 0 < delta < 16 else bytes([field]) + encode(key * 2)
        last = key
        if field not in BOOLEANS:
            out += write(item, field)
    return bytes(out) + b"\0"


def trim(data):
    """Drops row group zero, moves the remaining chunks and updates their offsets."""
    size = int.from_bytes(data[-8:-4], "little")
    footer, _ = read(data, len(data) - 8 - size, STRUCT)
    groups = footer[4][1][1][1:]
    output = bytearray(b"PAR1")
    for ordinal, group in enumerate(groups):
        group[5] = (6, len(output))
        group[7] = (4, ordinal)
        for chunk in group[1][1][1]:
            for index in (4, 5, 6, 7):
                chunk.pop(index, None)
            metadata = chunk[3][1]
            start, length = metadata[9][1], metadata[7][1]
            metadata[9] = (6, len(output))
            output += data[start:start + length]
    footer[4] = (LIST, (STRUCT, groups))
    footer[3] = (6, sum(group[3][1] for group in groups))
    encoded = write(footer, STRUCT)
    return bytes(output) + encoded + len(encoded).to_bytes(4, "little") + b"PAR1"


if __name__ == "__main__":
    pathlib.Path(sys.argv[2]).write_bytes(trim(pathlib.Path(sys.argv[1]).read_bytes()))
