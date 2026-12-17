# JSON conformance corpus

R14 adds version 1 of a hand-parsed JSON corpus in JsonConformanceCorpusTests. Each case includes SQL and expected CLR type/value or a FormatException. No reflection serialization is required.

TechnicalSpecification chapter 14 maps extraction and inspection to cases 1-11, containment to 12-13, schema inference to 14-15 and aggregation to 16-17; cases 18-20 enforce invalid input and arity. SQL NULL and JSON null have separate cases.

Remaining corpus gaps include path-list outputs, escaped members, recursive containment, group schema reconciliation, empty aggregates, duplicate keys and window aggregation. Existing focused JSON tests cover several of these. Mutation and normalization are outside scope.
