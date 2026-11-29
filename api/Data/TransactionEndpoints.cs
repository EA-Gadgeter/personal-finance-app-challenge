using Finance.Api.Auth;
using Npgsql;

namespace Finance.Api.Data;

internal static class TransactionEndpoints
{
    private const int PageSize = 10;

    public static void MapTransactionEndpoints(this WebApplication app) =>
        app.MapGet("/api/transactions", GetTransactions).RequireAuthorization();

    private static async Task<IResult> GetTransactions(
        HttpContext context, AuthDbContext db, NpgsqlDataSource dataSource, StarterData starterData,
        SessionTokens tokens, string? search, string? category, string? sort, long? page,
        CancellationToken cancellationToken)
    {
        var identity = SessionTokens.ReadIdentity(context.User)!.Value;
        if (!await starterData.TrySeedAsync(identity.UserId, cancellationToken))
        {
            return Results.Problem("Could not initialize your account. Try again.", statusCode: 503);
        }

        var result = await ReadPageAsync(dataSource, identity.UserId, search, category, sort, page, cancellationToken);
        return await tokens.TryRenewAsync(context.Response, db, identity, cancellationToken)
            ? Results.Ok(result)
            : Results.Challenge();
    }

    private static async Task<TransactionPage> ReadPageAsync(
        NpgsqlDataSource dataSource, string ownerId, string? search, string? category, string? sort,
        long? requestedPage, CancellationToken cancellationToken)
    {
        var order = sort?.Trim().ToLowerInvariant() switch
        {
            "oldest" => "date ASC, id ASC",
            "a-to-z" => "lower(name) ASC, date DESC, id ASC",
            "z-to-a" => "lower(name) DESC, date DESC, id ASC",
            "highest" => "amount DESC, date DESC, id ASC",
            "lowest" => "amount ASC, date DESC, id ASC",
            _ => "date DESC, id ASC"
        };

        // Keep the count and the selected rows in one statement so they share a database snapshot.
        await using var command = dataSource.CreateCommand($"""
            WITH matching AS NOT MATERIALIZED (
                SELECT id, avatar, name, category, date, amount, recurring
                FROM transactions
                WHERE owner_id = $1
                  AND ($2 = '' OR strpos(lower(name), lower($2)) > 0)
                  AND ($3 = '' OR lower(category) = lower($3))
            ), page_info AS (
                SELECT count(*) AS total_count,
                    least($4, greatest(1, (count(*) + {PageSize - 1}) / {PageSize})) AS page
                FROM matching
            )
            SELECT id, avatar, name, category, date, amount, recurring, page, total_count
            FROM page_info
            LEFT JOIN LATERAL (
                SELECT id, avatar, name, category, date, amount, recurring
                FROM matching
                ORDER BY {order}
                LIMIT {PageSize} OFFSET (page_info.page - 1) * {PageSize}
            ) AS page_rows ON true
            ORDER BY {order}
            """);
        category = category?.Trim();
        command.Parameters.AddWithValue(ownerId);
        command.Parameters.AddWithValue(search?.Trim() ?? "");
        command.Parameters.AddWithValue(string.Equals(category, "all", StringComparison.OrdinalIgnoreCase)
            ? "" : category ?? "");
        command.Parameters.AddWithValue(Math.Max(1, requestedPage ?? 1));

        var rows = new List<TransactionRow>(PageSize);
        var page = 1L;
        var totalCount = 0L;
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            page = reader.GetInt64(7);
            totalCount = reader.GetInt64(8);
            if (!reader.IsDBNull(0))
            {
                rows.Add(new TransactionRow(reader.GetInt64(0), reader.GetString(1), reader.GetString(2),
                    reader.GetString(3), reader.GetFieldValue<DateTimeOffset>(4), reader.GetDecimal(5),
                    reader.GetBoolean(6)));
            }
        }
        return new TransactionPage(rows, page, totalCount);
    }

    private sealed record TransactionPage(List<TransactionRow> Rows, long Page, long TotalCount);
    private sealed record TransactionRow(long Id, string Avatar, string Name, string Category, DateTimeOffset Date,
        decimal Amount, bool Recurring);
}
