# Arrow IPC fixture provenance

These binary fixtures were written by the independent Apache Arrow C# implementation, `Apache.Arrow` and `Apache.Arrow.Compression` 23.0.0 from nuget.org, using [docs/arrow-ipc/Generate.cs](../../../../docs/arrow-ipc/Generate.cs). The generator is deterministic; rerunning it outside the repository reproduces these SHA-256 hashes. ReactiveDB code did not produce any fixture byte.

| File | Bytes | SHA-256 | Content |
| --- | ---: | --- | --- |
| `primitives.arrows` | 4760 | `34fbc26335fe01ef9d7a06074ee3b051ad87606f66d11c4ec9a112e85737837d` | Stream: schema with all eight integer widths, Boolean and UTF-8 fields plus custom metadata; batches of 3, 0 and 11 rows with nulls, false, empty and non-ASCII text. |
| `schema-only.arrows` | 560 | `afe321481b1f56da8dd4371e97e2781b3adc8fac292158c2776c68a8275671c4` | Stream: the same schema followed by the end-of-stream marker. |
| `eos-only.arrows` | 8 | `72a4fa3544e43a836ffcb268ce06ccdbc55d44d5e6b1b1c19216a53ea98301fd` | Stream: an end-of-stream marker with no schema. |
| `primitives.arrow` | 3042 | `3c50bc7e6e877015345df940d1b0cfb803255e85561cfafe46f6cf7dd5a3de21` | IPC file format containing the first primitive batch. |
| `zstd.arrows` | 1832 | `690216f6087fd4682ed88346fd2fbfeb573a4923ae8877214154eaece23d1637` | Stream: the first primitive batch with ZSTD body compression. |
| `lz4.arrows` | 2016 | `612b406081f03f9a7143fc4e440e68aa7b89d174226cb46090767afe70ab5a18` | Stream: the first primitive batch with LZ4 frame body compression. |
| `floats.arrows` | 1392 | `5ac5fefa14d9598910f9d5baa0ee0fc5eec7dc37911ba8d2aaca64b9212c8c4e` | Stream: nullable HALF, SINGLE and DOUBLE fields plus a non-nullable DOUBLE field; a 9-row batch with negative and positive zero, maximum, minimum, smallest subnormal, quiet NaN with payload 1, both infinities and a null row, then an empty batch. |
| `date32.arrows` | 392 | `234d420fcbbd07c1d2f8ff5256078715a89dda2122d21e454cd0d9113b799135` | Stream: one nullable `Date` (DAY) field, containing 2024-02-29 and a null. |
| `dictionary.arrows` | 664 | `bfc4e5f65b73590a40f894d00bebc010c0a339f6e813017a307e342ec28eab4b` | Stream: one dictionary-encoded UTF-8 field. |
| `large-utf8.arrows` | 400 | `06294fca8e9b5abd09a432246a64d681e497e015fcc7a9a7ab7c1bf63af42b14` | Stream: one `LargeUtf8` field. |
| `binary.arrows` | 1040 | `d9ddcbd3f4106a27be1722b8eb2f415e1b2749f5d741c470cf47d2436049c454` | Stream: nullable `Binary` field; batches of 3, 0 and 3 rows with arbitrary bytes, an empty array and null. |
| `binary.arrow` | 634 | `b7e0bd7a1d7da65a0530cfddc0fbc0861905e913e6352e8df175aecf2677e5f7` | File: the first 3-row binary batch. |

The binary fixtures use the separate deterministic [GenerateBinary.cs](../../../../docs/arrow-ipc/GenerateBinary.cs) generator with `Apache.Arrow` 23.0.0. The nonempty value is the byte sequence `00 FF 80 C0 00 FE`; it includes embedded zero and invalid UTF-8. The generator's optional managed stream and file arguments check output using the independent readers.

The generator also writes `smoke.arrows` (1176 bytes, SHA-256 `2433583be2650fc6481e4f4151ca97af043cdcc8d5f6389c19b7793c9deb5980`): an `id` Int32, `label` Utf8, `flag` Bool, `ratio` DOUBLE and `scale` SINGLE stream with two rows, including negative zero, NaN, positive infinity and a null float. Its base64 text is embedded in `samples/Smoke/PortableChecks.cs` for the packaged Native AOT consumer.

Apache Arrow is licensed under the Apache License, Version 2.0. The fixture bytes are generated data rather than copied Apache Arrow source.

## Recursive dictionary fixtures

`GenerateNestedDictionaries.py` generates these files using independent Apache
PyArrow 23.0.0, downloaded as the CPython 3.12 Windows wheel from PyPI. PyArrow
is Apache-2.0 licensed. Generated values are synthetic and contain no project
information. The downloaded wheel and Python runtime were treated as untrusted
tooling, used only for this local generation and independent readback. No
ReactiveDB writer generated or modified these bytes.

Each file contains dictionary children beneath struct, list and map columns,
plus dictionaries whose struct/list/map values themselves contain dictionary
children. Stream update fixtures contain two batches; the file fixture contains
one batch because dictionary replacement is not permitted in IPC files. The
delta fixture enables `emit_dictionary_deltas`; the replacement fixture uses
the default replacement mode. Null indices, empty containers and null child
values are included. The generator reads every output back using PyArrow.

| File | Bytes | SHA-256 |
| --- | ---: | --- |
| `nested-dictionary-delta.arrows` | 6768 | `17cace18f14e14b23fceb16206302f70347902463204de339e7eca49a051c15e` |
| `nested-dictionary-replacement.arrows` | 6816 | `6b318e4c883ab9d6c6333fed1714a5dfff6b355240bc1852cb40391acad58d3e` |
| `nested-dictionary.arrow` | 5306 | `4c21aec1ebdacfbe219f94b7699ef726eedce884d69c4007330a770c7b9fb059` |
| `nested-dictionary.arrows` | 3936 | `c3c6604aa6987cac728797cb56d7be571b410d1fade618a2ca6f0d7a38db2b9d` |

`GenerateChildOnlyReplacement.py` independently writes a two-batch PyArrow
23.0.0 stream whose parent dictionary values are lists containing a child
string dictionary. It retains the child replacement message (id 1) and omits
the second parent dictionary message (id 0), without modifying any retained
message bytes. Independent PyArrow readback resolves the first batch to `red`
when materialized before the update and the second batch to `gold`. PyArrow's
earlier raw RecordBatch also reflects the replacement; the materialized first
Python row remains `red`. The managed test checks materialized row stability.
This fixture uses the same Apache-2.0 implementation and synthetic data policy.

| File | Bytes | SHA-256 |
| --- | ---: | --- |
| `nested-child-only-replacement.arrows` | 1176 | `e6190c76bf0e092d44423729213dd9bc5644143b7d87fb95f8f119f6f5df7f83` |
