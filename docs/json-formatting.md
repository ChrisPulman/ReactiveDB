# JSON formatting

`json(document)` parses and minifies a JSON document. `json_pretty(document)` parses and formats it with four-space indentation. Both propagate SQL NULL and reject malformed JSON with a format error. JSON values such as `null` remain JSON text.
