# JSON Lines buffering

Records start with at most 4096 bytes and grow geometrically up to the configured limit. Large limits do not allocate large record buffers up front. Buffers are reused across records. LF, CRLF, and final unterminated records follow https://jsonlines.org/. Cancellation and stream or JSON errors propagate to the reader.
