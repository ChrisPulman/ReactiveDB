JSON_SET, JSON_INSERT, JSON_REPLACE and JSON_REMOVE edit a document at a single destination. Required SQL null arguments propagate SQL null. Replacement arguments represent JSON values, preserving numeric tokens and distinguishing JSON null from SQL null.

Set replaces or adds; insert preserves existing members including JSON null; replace changes existing destinations; remove deletes members and shifts arrays. Empty paths select the root. Set and insert create missing parents when the path determines their type. Scalar parents and out-of-range array locations remain unchanged. Array length and append selectors append. JSON Pointer escapes and quoted JSONPath members are supported. Inputs remain immutable.

Editing paths accept at most 64 segments in either grammar. Deeper paths fail before recursive editing begins. A malformed document or replacement value raises `FormatException`.
