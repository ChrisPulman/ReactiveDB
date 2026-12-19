# JSON_CONTAINS

JSON_CONTAINS(haystack, needle) searches JSON values recursively. Objects match subsets of case-sensitive fields; arrays match unordered subsets. SQL NULL propagates, malformed JSON raises `FormatException`, and strings require JSON double quotes.
