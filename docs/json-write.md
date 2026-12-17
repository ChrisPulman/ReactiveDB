# JSON constructors

TO_JSON and JSON_QUOTE serialize SQL scalar, list and struct values. ARRAY_TO_JSON requires a list; ROW_TO_JSON requires a struct. SQL null remains SQL null. JSON_ARRAY accepts any number of values and includes null elements. JSON_OBJECT accepts key/value pairs, skips null keys and preserves null values. Serialization uses Utf8JsonWriter without reflection.
