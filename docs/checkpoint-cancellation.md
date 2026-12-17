# Checkpoint cancellation

Table checkpoint codecs check cancellation before each row callback and after the final callback. Cancelled writes remove their temporary file and preserve the previous snapshot. Cancelled recovery releases its file lease and leaves committed data available for reopening.

Generated array contracts preserve registered row converters. Custom whole-array converters and reference handlers retain the original array contract, including references shared between rows; cancellation is checked immediately before and after the array codec. Tokens that cannot be cancelled retain the whole-array fast path. Cancellation cannot interrupt user code inside a converter.

Standalone snapshots retain streaming asynchronous JSON APIs and check cancellation before returning a loaded table. Empty storage scans observe cancellation before allocating their result.
