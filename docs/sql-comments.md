# SQL comments

SQL reads and writes accept line comments beginning with -- and nested block comments delimited by /* and */. Comment text becomes whitespace so adjacent tokens remain separate. Quoted literals and identifiers retain comment markers and doubled quote escapes. An unterminated block comment raises FormatException.
