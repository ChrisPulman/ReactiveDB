# Parquet gzip codec

The internal page codec writes a single gzip member and reads concatenated members. Decoding validates each member header, checksum, and uncompressed size, as well as the page's expected total length. Invalid or truncated streams are rejected.

Format reference: [Parquet compression](https://parquet.apache.org/docs/file-format/data-pages/compression/) and [RFC 1952](https://www.rfc-editor.org/rfc/rfc1952).
