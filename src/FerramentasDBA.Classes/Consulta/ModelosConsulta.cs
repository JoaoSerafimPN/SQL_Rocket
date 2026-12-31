namespace FerramentasDBA.Classes.Consulta;

public sealed record ModeloConsulta(string Nome, string Texto);

/// <summary>Pontos de partida prontos, já escritos com boas práticas.</summary>
public static class ModelosConsulta
{
    public static IReadOnlyList<ModeloConsulta> Todos { get; } = new[]
    {
        new ModeloConsulta("UPDATE seguro (confere antes do COMMIT)", """
            -- 1) Confira quais linhas serão alteradas.
            SELECT Id, Coluna
            FROM dbo.Tabela
            WHERE Id = 1;

            -- 2) Altere dentro de uma transação que se desfaz se a quantidade não for a esperada.
            SET XACT_ABORT ON;
            BEGIN TRANSACTION;

            UPDATE dbo.Tabela
            SET Coluna = 'novo valor'
            WHERE Id = 1;

            IF @@ROWCOUNT = 1
                COMMIT TRANSACTION;
            ELSE
            BEGIN
                ROLLBACK TRANSACTION;
                PRINT 'Quantidade inesperada de linhas: nada foi alterado.';
            END;
            """),
        new ModeloConsulta("DELETE em lotes (não trava a tabela)", """
            DECLARE @linhas int = 1;

            WHILE @linhas > 0
            BEGIN
                DELETE TOP (4000)
                FROM dbo.Tabela
                WHERE DataRegistro < '20250101';

                SET @linhas = @@ROWCOUNT;
            END;
            """),
        new ModeloConsulta("Transação com TRY / CATCH", """
            SET XACT_ABORT ON;

            BEGIN TRY
                BEGIN TRANSACTION;

                -- comandos aqui

                COMMIT TRANSACTION;
            END TRY
            BEGIN CATCH
                IF XACT_STATE() <> 0
                    ROLLBACK TRANSACTION;

                THROW;
            END CATCH;
            """),
        new ModeloConsulta("Paginação (OFFSET / FETCH)", """
            DECLARE @pagina int = 1, @tamanho int = 50;

            SELECT Id, Nome
            FROM dbo.Tabela
            ORDER BY Id
            OFFSET (@pagina - 1) * @tamanho ROWS
            FETCH NEXT @tamanho ROWS ONLY;
            """),
        new ModeloConsulta("Filtro por período que usa índice", """
            DECLARE @inicio date = '20260101', @fim date = '20260201';

            -- Intervalo aberto no fim: pega o último dia inteiro, com hora.
            SELECT Id, DataRegistro
            FROM dbo.Tabela
            WHERE DataRegistro >= @inicio
              AND DataRegistro < @fim
            ORDER BY DataRegistro;
            """),
        new ModeloConsulta("Registros sem correspondência (NOT EXISTS)", """
            SELECT c.Id, c.Nome
            FROM dbo.Cliente AS c
            WHERE NOT EXISTS
            (
                SELECT 1
                FROM dbo.Pedido AS p
                WHERE p.ClienteId = c.Id
            );
            """),
        new ModeloConsulta("Quem está bloqueando quem", """
            SELECT r.session_id AS sessao_bloqueada,
                   r.blocking_session_id AS sessao_bloqueadora,
                   r.wait_type,
                   r.wait_time / 1000 AS espera_segundos,
                   DB_NAME(r.database_id) AS banco,
                   t.text AS comando
            FROM sys.dm_exec_requests AS r
            CROSS APPLY sys.dm_exec_sql_text(r.sql_handle) AS t
            WHERE r.blocking_session_id <> 0
            ORDER BY r.wait_time DESC;
            """)
    };
}
