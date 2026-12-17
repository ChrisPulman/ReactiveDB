# Regex newline options

REGEXP_MATCHES and REGEXP_FULL_MATCH accept s to let dots consume newline characters. The m, n and p options restore newline-sensitive dots. Options are processed from left to right. Anchors continue to refer to the entire input. Literal and case options can be combined with these flags. Null arguments return null and invalid options raise FormatException. The existing bounded matcher retains its input, pattern and operation limits.
