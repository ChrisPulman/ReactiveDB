# Generated CSV round trips

The seeded round-trip test exercises multiple records and dialects, including tab delimiters and an alternate quote character. It independently encodes input with CRLF separators and no final terminator, checks minimal writer output, and reads both through varying short fragments. The bounded corpus covers Unicode, quotes, delimiters, embedded line endings, whitespace, null, and empty text. Seed 39122 makes failures reproducible.
