using System.Net;
using System.Net.Http.Json;
using Npgsql;
using Xunit;

namespace Finance.Api.Tests;

public partial class AuthTests
{
    private const string TransactionsPath = "/api/transactions";

    [Fact]
    public async Task TransactionsRequireASession()
    {
        using var app = new AuthApp();
        using var browser = app.CreateBrowser();
        using var response = await browser.GetAsync(TransactionsPath);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    [Trait("Dependency", "PostgreSQL")]
    public async Task TransactionsPageFiltersSortsAndClampsWithinTheCurrentAccount()
    {
        var connection = LiveConnection();
        using var app = new AuthApp(connection);
        using var first = app.CreateBrowser();
        using var second = app.CreateBrowser();
        await CreateAndSignIn(first, NewEmail());
        await CreateAndSignIn(second, NewEmail());
        var secondAccount = await second.GetFromJsonAsync<Account>("/api/auth/me");

        await using var db = new NpgsqlConnection(connection);
        await db.OpenAsync();
        await using var rename = new NpgsqlCommand("""
            UPDATE transactions SET name = 'Private Bites'
            WHERE owner_id = $1 AND name = 'Savory Bites Bistro'
            """, db);
        rename.Parameters.AddWithValue(secondAccount!.Id);
        Assert.Equal(1, await rename.ExecuteNonQueryAsync());

        var initial = await ReadTransactions(first);
        Assert.Equal(1, initial.Page);
        Assert.Equal(49, initial.TotalCount);
        Assert.Equal(10, initial.Rows.Length);
        Assert.Equal("Savory Bites Bistro", initial.Rows[0].Name);
        Assert.Equal(new DateTimeOffset(2024, 8, 19, 20, 23, 11, TimeSpan.Zero), initial.Rows[0].Date);

        var last = await ReadTransactions(first, "?page=999");
        Assert.Equal(5, last.Page);
        Assert.Equal(49, last.TotalCount);
        Assert.Equal(9, last.Rows.Length);
        Assert.Empty(initial.Rows.Select(row => row.Id).Intersect(last.Rows.Select(row => row.Id)));

        const string filters = "?search=BITES&category=dining%20out&sort=highest";
        var filtered = await ReadTransactions(first, filters);
        Assert.Equal(1, filtered.TotalCount);
        Assert.Equal("Savory Bites Bistro", Assert.Single(filtered.Rows).Name);
        Assert.Equal("Private Bites", Assert.Single((await ReadTransactions(second, filters)).Rows).Name);

        var empty = await ReadTransactions(first, "?search=bites&category=Bills&page=10");
        Assert.Equal(1, empty.Page);
        Assert.Equal(0, empty.TotalCount);
        Assert.Empty(empty.Rows);
        Assert.Empty((await ReadTransactions(first, "?search=%25")).Rows);

        var fixture = new List<TransactionResult>();
        for (var page = 1; page <= 5; page++)
        {
            fixture.AddRange((await ReadTransactions(first, $"?page={page}")).Rows);
        }
        Assert.Equal(49, fixture.DistinctBy(row => row.Id).Count());
        var sortCases = new (string Sort, IEnumerable<TransactionResult> Expected)[]
        {
            ("oldest", fixture.OrderBy(row => row.Date).ThenBy(row => row.Id)),
            ("a-to-z", fixture.OrderBy(row => row.Name, StringComparer.OrdinalIgnoreCase)
                .ThenByDescending(row => row.Date).ThenBy(row => row.Id)),
            ("z-to-a", fixture.OrderByDescending(row => row.Name, StringComparer.OrdinalIgnoreCase)
                .ThenByDescending(row => row.Date).ThenBy(row => row.Id)),
            ("highest", fixture.OrderByDescending(row => row.Amount).ThenByDescending(row => row.Date).ThenBy(row => row.Id)),
            ("lowest", fixture.OrderBy(row => row.Amount).ThenByDescending(row => row.Date).ThenBy(row => row.Id))
        };
        foreach (var (sort, expected) in sortCases)
        {
            Assert.Equal(expected.Take(10), (await ReadTransactions(first, $"?sort={sort}")).Rows);
        }
    }

    [Fact]
    [Trait("Dependency", "PostgreSQL")]
    public async Task TiesKeepTheirOrderAcrossPagesAndTransactionsRenewAnExistingSession()
    {
        var connection = LiveConnection();
        using var app = new AuthApp(connection);
        using var browser = app.CreateBrowser();
        using var tokenOnly = app.CreateBrowser();
        var jwt = await CreateAndSignIn(browser, NewEmail());
        var account = await browser.GetFromJsonAsync<Account>("/api/auth/me");

        await using var db = new NpgsqlConnection(connection);
        await db.OpenAsync();
        // Reproduce the database state of a session issued before the starter-data migration.
        await using var reset = new NpgsqlCommand("""
            DELETE FROM balances WHERE owner_id = @owner;
            DELETE FROM transactions WHERE owner_id = @owner;
            DELETE FROM budgets WHERE owner_id = @owner;
            DELETE FROM pots WHERE owner_id = @owner;
            UPDATE "AspNetUsers" SET seeded = false WHERE "Id" = @owner;
            """, db);
        reset.Parameters.AddWithValue("owner", account!.Id);
        await reset.ExecuteNonQueryAsync();

        app.Clock.Advance(TimeSpan.FromMinutes(20));
        using var seeded = await browser.GetAsync(TransactionsPath);
        Assert.Equal(HttpStatusCode.OK, seeded.StatusCode);
        Assert.Equal(49, (await seeded.Content.ReadFromJsonAsync<TransactionPage>())!.TotalCount);
        var renewed = ReadSessionToken(seeded);
        Assert.NotEqual(jwt, renewed);
        app.Clock.Advance(TimeSpan.FromMinutes(15));
        using var expired = await GetWithToken(tokenOnly, jwt, TransactionsPath);
        Assert.Equal(HttpStatusCode.Unauthorized, expired.StatusCode);
        using var active = await browser.GetAsync(TransactionsPath);
        Assert.Equal(HttpStatusCode.OK, active.StatusCode);

        await using var insert = new NpgsqlCommand("""
            INSERT INTO transactions (owner_id, avatar, name, category, date, amount, recurring)
            SELECT $1, '', 'Tie Example', 'Bills',
                CASE WHEN n = 12 THEN '2024-08-21T00:00:00Z'::timestamptz
                     ELSE '2024-08-20T00:00:00Z'::timestamptz END,
                -12.50, false
            FROM generate_series(1, 12) AS rows(n)
            RETURNING id
            """, db);
        insert.Parameters.AddWithValue(account.Id);
        var ids = new List<long>();
        await using (var rows = await insert.ExecuteReaderAsync())
        {
            while (await rows.ReadAsync())
            {
                ids.Add(rows.GetInt64(0));
            }
        }

        foreach (var sort in new[] { "a-to-z", "z-to-a", "highest", "lowest" })
        {
            const string search = "?search=tie%20example&category=Bills";
            var first = await ReadTransactions(browser, $"{search}&sort={sort}");
            var second = await ReadTransactions(browser, $"{search}&sort={sort}&page=2");
            Assert.Equal(12, first.TotalCount);
            Assert.Equal(10, first.Rows.Length);
            Assert.Equal(2, second.Rows.Length);
            Assert.Equal(ids.TakeLast(1).Concat(ids.SkipLast(1)),
                first.Rows.Concat(second.Rows).Select(row => row.Id));
        }
    }

    private static async Task<TransactionPage> ReadTransactions(HttpClient browser, string query = "") =>
        (await browser.GetFromJsonAsync<TransactionPage>(TransactionsPath + query))!;

    private sealed record TransactionPage(TransactionResult[] Rows, long Page, long TotalCount);
    private sealed record TransactionResult(long Id, string Name, DateTimeOffset Date, decimal Amount);
}
