# Recovery framing

Checkpoint and journal recovery validates the complete outer envelope before reconstructing tables. Invalid roots, unknown format identifiers, missing headers, nonintegral or negative versions, invalid commit identifiers, duplicate case-insensitive table or sequence names, and unexpected outer field counts throw InvalidDataException. Malformed table, view, index, sequence or row content inside a checksum-valid envelope also throws InvalidDataException, with the decoder failure as its inner exception. An entry for a typed table that the host schema has not registered throws InvalidOperationException, because the host configuration is at fault.

Validation preserves the existing checkpoint and journal encodings, including legacy checkpoints and optional SQL index records. Cancellation is observed while scanning entries. Fixtures compute SHA-256 independently before passing malformed JSON envelopes through the file reader.

JSON syntax follows [RFC 8259](https://www.rfc-editor.org/rfc/rfc8259); a syntactically valid JSON value still requires the recovery envelope described above.
