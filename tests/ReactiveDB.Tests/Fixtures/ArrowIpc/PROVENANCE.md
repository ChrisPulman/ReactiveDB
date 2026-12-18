# Arrow IPC fixture provenance

These binary fixtures were written by the independent Apache Arrow C# implementation, `Apache.Arrow` and `Apache.Arrow.Compression` 23.0.0 from nuget.org, using [docs/arrow-ipc/Generate.cs](../../../../docs/arrow-ipc/Generate.cs). The generator is deterministic; rerunning it outside the repository reproduces these SHA-256 hashes. ReactiveDB code did not produce any fixture byte.

| File | Bytes | SHA-256 | Content |
| --- | ---: | --- | --- |
| `primitives.arrows` | 4760 | `34fbc26335fe01ef9d7a06074ee3b051ad87606f66d11c4ec9a112e85737837d` | Stream: schema with all eight integer widths, Boolean and UTF-8 fields plus custom metadata; batches of 3, 0 and 11 rows with nulls, false, empty and non-ASCII text. |
| `schema-only.arrows` | 560 | `afe321481b1f56da8dd4371e97e2781b3adc8fac292158c2776c68a8275671c4` | Stream: the same schema followed by the end-of-stream marker. |
| `eos-only.arrows` | 8 | `72a4fa3544e43a836ffcb268ce06ccdbc55d44d5e6b1b1c19216a53ea98301fd` | Stream: an end-of-stream marker with no schema. |
| `primitives.arrow` | 3042 | `3c50bc7e6e877015345df940d1b0cfb803255e85561cfafe46f6cf7dd5a3de21` | IPC file format containing the first primitive batch. |
| `zstd.arrows` | 1832 | `690216f6087fd4682ed88346fd2fbfeb573a4923ae8877214154eaece23d1637` | Stream: the first primitive batch with ZSTD body compression. |
| `float64.arrows` | 400 | `90e3ec2f946a44d9cf6ba0009f969be75ff67dbd34491b7a60e361f35cd132df` | Stream: one nullable `FloatingPoint` field. |
| `dictionary.arrows` | 664 | `bfc4e5f65b73590a40f894d00bebc010c0a339f6e813017a307e342ec28eab4b` | Stream: one dictionary-encoded UTF-8 field. |
| `large-utf8.arrows` | 400 | `06294fca8e9b5abd09a432246a64d681e497e015fcc7a9a7ab7c1bf63af42b14` | Stream: one `LargeUtf8` field. |

The generator also writes `smoke.arrows` (792 bytes, SHA-256 `5ba6978561fe39fb3ceb782ae23a1c6a802ee7905c61bf415c833d9623aa73fd`): an `id` Int32, `label` Utf8 and `flag` Bool stream with two rows. Its base64 text is embedded in `samples/Smoke/PortableChecks.cs` for the packaged Native AOT consumer.

Apache Arrow is licensed under the Apache License, Version 2.0. The fixture bytes are generated data rather than copied Apache Arrow source.
