# Binary UTF-8 decoding

Use `decode(blob, on_error)` to control malformed UTF-8 handling. The default policy, `'strict'`, throws for invalid input. `'replace'` emits `?` for malformed sequences; `'ignore'` omits them. Policies are case insensitive. A null binary operand or policy produces null.

For example, `SELECT decode(unhex('61FF62'), 'replace')` returns `a?b`. `encode(text)` continues to produce UTF-8 bytes.
