# JSON_MERGE_PATCH

Applies two or more JSON string arguments from left to right using RFC 7396. Object patches merge recursively; null members delete keys. Arrays and scalars replace the target. JSON null produces the JSON string null; SQL NULL propagates. Invalid JSON, non-string arguments and fewer than two arguments raise FormatException.

Reference: https://www.rfc-editor.org/rfc/rfc7396
