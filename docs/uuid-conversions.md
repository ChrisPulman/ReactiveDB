# UUID conversions and timestamp extraction

UUID values cast to BLOB as exactly sixteen bytes in network byte order. Casting that BLOB back to UUID preserves every bit. Invalid binary lengths fail CAST and produce NULL with TRY_CAST. NULL inputs remain NULL.

`UUID_EXTRACT_VERSION` returns the complete version nibble, including zero and hexadecimal versions ten through fifteen, regardless of variant bits. `UUID_EXTRACT_TIMESTAMP` requires version seven and throws for every other version. Malformed identifier text and incompatible scalar inputs fail extraction. Version seven timestamps use the first six bytes as unsigned Unix milliseconds and return a UTC timestamp.

Examples:

```sql
SELECT '00112233-4455-6677-8899-aabbccddeeff'::UUID::BLOB::UUID;
SELECT uuid_extract_timestamp('0196f97a-db14-71c3-9132-9f0b1334466f');
```

The second example returns `2025-05-22 19:31:40.436+00`. No temporal generator overload is exposed.
