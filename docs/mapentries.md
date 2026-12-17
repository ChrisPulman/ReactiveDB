# Map entry conversion

MAP_ENTRIES(map) returns ordered structs with key and value fields. MAP_FROM_ENTRIES(entries) accepts a list of two-field structs or tuples in field order. Keys retain their SQL types and insertion order; values may be null. Null input returns null. Empty lists produce empty maps. Null keys, duplicate keys, invalid shapes and incorrect argument counts raise FormatException.
