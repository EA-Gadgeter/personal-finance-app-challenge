using Npgsql;
using NpgsqlTypes;

namespace Finance.Api.Data;

internal sealed class StarterData(NpgsqlDataSource source, ILogger<StarterData> logger)
{
    public async Task<bool> TrySeedAsync(string ownerId, CancellationToken cancellationToken)
    {
        try
        {
            await using var connection = await source.OpenConnectionAsync(cancellationToken);
            await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
            await using var claim = new NpgsqlCommand("""
                UPDATE "AspNetUsers" SET seeded = true WHERE "Id" = $1 AND NOT seeded
                """, connection, transaction);
            claim.Parameters.AddWithValue(ownerId);
            if (await claim.ExecuteNonQueryAsync(cancellationToken) == 0)
            {
                return true;
            }

            using var stream = typeof(StarterData).Assembly.GetManifestResourceStream("Finance.StarterData.json")
                ?? throw new InvalidOperationException("The starter data resource is missing.");
            using var reader = new StreamReader(stream);
            var fixture = await reader.ReadToEndAsync(cancellationToken);
            await using var inserts = new NpgsqlBatch(connection, transaction);
            AddInsert("""
                INSERT INTO balances (owner_id, current, income, expenses)
                SELECT $1, current, income, expenses
                FROM jsonb_to_record($2 -> 'balance') AS seed(current numeric, income numeric, expenses numeric)
                """);
            AddInsert("""
                INSERT INTO transactions (owner_id, avatar, name, category, date, amount, recurring)
                SELECT $1, avatar, name, category, date, amount, recurring
                FROM jsonb_to_recordset($2 -> 'transactions') AS seed(
                    avatar text, name text, category text, date timestamptz, amount numeric, recurring boolean)
                """);
            AddInsert("""
                INSERT INTO budgets (owner_id, category, maximum, theme)
                SELECT $1, category, maximum, theme
                FROM jsonb_to_recordset($2 -> 'budgets') AS seed(category text, maximum numeric, theme text)
                """);
            AddInsert("""
                INSERT INTO pots (owner_id, name, target, total, theme)
                SELECT $1, name, target, total, theme
                FROM jsonb_to_recordset($2 -> 'pots') AS seed(name text, target numeric, total numeric, theme text)
                """);
            await inserts.ExecuteNonQueryAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return true;

            void AddInsert(string sql)
            {
                var command = new NpgsqlBatchCommand(sql);
                command.Parameters.Add(new NpgsqlParameter { Value = ownerId });
                command.Parameters.Add(new NpgsqlParameter { NpgsqlDbType = NpgsqlDbType.Jsonb, Value = fixture });
                inserts.BatchCommands.Add(command);
            }
        }
        catch (Exception error) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogError(error, "Could not initialize finance data for account {OwnerId}.", ownerId);
            return false;
        }
    }
}
