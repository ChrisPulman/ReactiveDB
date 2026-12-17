# JSON lines queries

Call QueryJsonLinesAsync on a caller-owned readable Stream with generated JsonTypeInfo, explicit column accessors, a positive maximum record byte length, SQL and cancellation. SELECT expressions, numeric filters and aggregates use the normal query engine. Use FROM read_ndjson('input') to bind the stream. Quoted SQL text is preserved. The stream remains open; malformed JSON fails during enumeration. JSON null records are passed to the caller's accessors.
