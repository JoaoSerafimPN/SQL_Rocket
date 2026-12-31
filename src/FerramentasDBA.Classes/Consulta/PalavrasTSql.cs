namespace FerramentasDBA.Classes.Consulta;

/// <summary>Palavras-chave e funções do T-SQL, usadas no colorido do editor e na análise.</summary>
public static class PalavrasTSql
{
    private static readonly HashSet<string> Chaves = new(StringComparer.OrdinalIgnoreCase)
    {
        "ADD", "ALL", "ALTER", "AND", "ANY", "APPLY", "AS", "ASC", "AUTHORIZATION", "BACKUP", "BEGIN", "BETWEEN",
        "BREAK", "BY", "CASCADE", "CASE", "CATCH", "CHECK", "CHECKPOINT", "CLOSE", "CLUSTERED", "COLUMN", "COMMIT",
        "CONSTRAINT", "CONTINUE", "CREATE", "CROSS", "CURRENT", "CURSOR", "DATABASE", "DBCC", "DEALLOCATE", "DECLARE",
        "DEFAULT", "DELETE", "DENY", "DESC", "DISTINCT", "DROP", "ELSE", "END", "ESCAPE", "EXCEPT", "EXEC", "EXECUTE",
        "EXISTS", "FETCH", "FOR", "FOREIGN", "FROM", "FULL", "FUNCTION", "GO", "GOTO", "GRANT", "GROUP", "HAVING",
        "IDENTITY_INSERT", "IF", "IN", "INCLUDE", "INDEX", "INNER", "INSERT", "INTERSECT", "INTO", "IS", "JOIN", "KEY",
        "KILL", "LEFT", "LIKE", "MERGE", "NEXT", "NOCOUNT", "NOLOCK", "NONCLUSTERED", "NOT", "NULL", "OF", "OFF",
        "OFFSET", "ON", "OPEN", "OPTION", "OR", "ORDER", "OUTER", "OUTPUT", "OVER", "PARTITION", "PERCENT", "PIVOT",
        "PRIMARY", "PRINT", "PROC", "PROCEDURE", "RAISERROR", "READUNCOMMITTED", "REBUILD", "RECOMPILE", "REFERENCES",
        "REORGANIZE", "RESTORE", "RETURN", "REVOKE", "RIGHT", "ROLLBACK", "ROWCOUNT", "ROWS", "SAVE", "SCHEMA",
        "SELECT", "SET", "STATISTICS", "TABLE", "THEN", "THROW", "TO", "TOP", "TRAN", "TRANSACTION", "TRIGGER",
        "TRUNCATE", "TRY", "UNION", "UNIQUE", "UNPIVOT", "UPDATE", "USE", "USING", "VALUES", "VIEW", "WAITFOR",
        "WHEN", "WHERE", "WHILE", "WITH"
    };

    private static readonly HashSet<string> Funcoes = new(StringComparer.OrdinalIgnoreCase)
    {
        "ABS", "AVG", "CAST", "CEILING", "CHARINDEX", "COALESCE", "CONCAT", "CONVERT", "COUNT", "COUNT_BIG",
        "DATEADD", "DATEDIFF", "DATEFROMPARTS", "DATEPART", "DATETRUNC", "DAY", "DB_ID", "DB_NAME", "DENSE_RANK",
        "EOMONTH", "ERROR_LINE", "ERROR_MESSAGE", "ERROR_NUMBER", "FIRST_VALUE", "FLOOR", "FORMAT", "GETDATE",
        "GETUTCDATE", "IIF", "ISNULL", "ISNUMERIC", "LAG", "LAST_VALUE", "LEAD", "LEN", "LOWER", "LTRIM", "MAX", "MIN",
        "MONTH", "NEWID", "NTILE", "NULLIF", "OBJECT_ID", "OBJECT_NAME", "RANK", "REPLACE", "ROUND", "ROW_NUMBER",
        "RTRIM", "SCOPE_IDENTITY", "STRING_AGG", "STUFF", "SUBSTRING", "SUM", "SUSER_SNAME", "SYSDATETIME", "TRIM",
        "TRY_CAST", "TRY_CONVERT", "UPPER", "XACT_STATE", "YEAR"
    };

    public static IEnumerable<string> Todas => Chaves.Concat(Funcoes);

    public static bool EhPalavraChave(string palavra) => Chaves.Contains(palavra);

    public static bool EhFuncao(string palavra) => Funcoes.Contains(palavra);
}
