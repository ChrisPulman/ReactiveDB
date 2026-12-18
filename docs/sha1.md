# SQL SHA-1 compatibility

Use `sha256()` for new SQL digest comparisons. Use `sha1(text)` or `sha1(blob)` only to run third-party SQL or compare values with third-party SHA-1 digests.
Text uses strict UTF-8 without normalization. Binary input uses the original bytes.
The result contains 40 lowercase hexadecimal characters. SQL NULL propagates.
Invalid arity and other operand types raise a format error.

**Security warning.** SHA-1 is vulnerable to collisions. Use this function only
for third-party SQL compatibility. Never use it for authentication, passwords,
signatures, or verifying untrusted data. The database does not use it for
storage integrity or signing.

```sql
SELECT sha1('abc');
-- a9993e364706816aba3e25717850c26c9cd0d89d
```
