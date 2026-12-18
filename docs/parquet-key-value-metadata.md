# File key/value metadata

`await Parquet.ReadKeyValueMetadataAsync(source, cancellationToken)` reads the compact footer of a readable, seekable caller-owned stream. The stream remains open; its position changes during reading. No data pages are decoded.

The read-only list retains footer ordering and duplicate keys. Keys are UTF-8 text. Values are raw byte arrays so arbitrary binary content is preserved. A null value means the optional value field was absent; an empty array means it was present but empty. Missing metadata returns an empty list. Returned arrays belong to the result and can be modified without changing the source.

The API validates file framing and entry field types; it does not validate unrelated schema or row group metadata. Invalid streams and malformed metadata throw. Cancellation is explicit.
