# JSON_GROUP_STRUCTURE

Combines nested JSON schemas across each group. Object fields merge recursively; numeric arrays widen and incompatible shapes become JSON. SQL nulls are ignored. Empty groups return SQL null. A malformed JSON observation raises `FormatException`. FILTER selects observations before inference.
