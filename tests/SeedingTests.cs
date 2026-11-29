using System.Net;
using System.Net.Http.Json;
using Npgsql;
using Xunit;

namespace Finance.Api.Tests;

public partial class AuthTests
{
    [Fact]
    [Trait("Dependency", "PostgreSQL")]
    public async Task PartialSeedRollsBackAndConcurrentLoginsCreateOneDataset()
    {
        var connection = LiveConnection();
        var email = NewEmail();
        using var app = new AuthApp(connection);
        using var first = app.CreateBrowser();
        using var second = app.CreateBrowser();
        await using var db = new NpgsqlConnection(connection);
        await db.OpenAsync();

        // Reject the last pot only for this account, after the balance and transactions were inserted.
        await using var createTrigger = new NpgsqlCommand($"""
            CREATE FUNCTION reject_seed_pot() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
                IF NEW.name = 'Holiday' AND EXISTS (
                    SELECT 1 FROM "AspNetUsers" WHERE "Id" = NEW.owner_id AND "Email" = '{email}'
                ) THEN
                    RAISE EXCEPTION 'Forced seed failure';
                END IF;
                RETURN NEW;
            END;
            $$;
            CREATE TRIGGER reject_seed_pot BEFORE INSERT ON pots
                FOR EACH ROW EXECUTE FUNCTION reject_seed_pot();
            """, db);
        await createTrigger.ExecuteNonQueryAsync();
        try
        {
            using var signup = await Post(first, "signup", new { email, password = Password });
            Assert.Equal(HttpStatusCode.Created, signup.StatusCode);
            await AssertDataset(db, email, seeded: false);

            using var failedLogin = await Post(first, "login", new { email, password = Password });
            Assert.Equal(HttpStatusCode.ServiceUnavailable, failedLogin.StatusCode);
            Assert.False(failedLogin.Headers.Contains("Set-Cookie"));
            await AssertDataset(db, email, seeded: false);
        }
        finally
        {
            await using var dropTrigger = new NpgsqlCommand("""
                DROP TRIGGER reject_seed_pot ON pots;
                DROP FUNCTION reject_seed_pot();
                """, db);
            await dropTrigger.ExecuteNonQueryAsync();
        }

        var logins = await Task.WhenAll(
            Post(first, "login", new { email, password = Password }),
            Post(second, "login", new { email, password = Password }));
        foreach (var login in logins)
        {
            using (login)
            {
                Assert.Equal(HttpStatusCode.NoContent, login.StatusCode);
            }
        }
        await AssertDataset(db, email, seeded: true);

        using var repeatedLogin = await Post(first, "login", new { email, password = Password });
        Assert.Equal(HttpStatusCode.NoContent, repeatedLogin.StatusCode);
        await AssertDataset(db, email, seeded: true);

        using var other = app.CreateBrowser();
        var otherEmail = NewEmail();
        await CreateAndSignIn(other, otherEmail);
        await AssertDataset(db, otherEmail, seeded: true);

        var firstAccount = await first.GetFromJsonAsync<Account>("/api/auth/me");
        await using var edit = new NpgsqlCommand("UPDATE balances SET current = 1 WHERE owner_id = $1", db);
        edit.Parameters.AddWithValue(firstAccount!.Id);
        Assert.Equal(1, await edit.ExecuteNonQueryAsync());
        await AssertDataset(db, otherEmail, seeded: true);
    }

    private static async Task AssertDataset(NpgsqlConnection db, string email, bool seeded)
    {
        await using var command = new NpgsqlCommand("""
            SELECT seeded,
                (SELECT count(*) FROM balances WHERE owner_id = u."Id"),
                (SELECT count(*) FROM transactions WHERE owner_id = u."Id"),
                (SELECT count(*) FROM budgets WHERE owner_id = u."Id"),
                (SELECT count(*) FROM pots WHERE owner_id = u."Id"),
                (SELECT current FROM balances WHERE owner_id = u."Id"),
                (SELECT amount FROM transactions
                    WHERE owner_id = u."Id" AND date = '2024-08-19T20:23:11Z'::timestamptz)
            FROM "AspNetUsers" u WHERE "Email" = $1
            """, db);
        command.Parameters.AddWithValue(email);
        await using var rows = await command.ExecuteReaderAsync();
        Assert.True(await rows.ReadAsync());
        Assert.Equal(seeded, rows.GetBoolean(0));
        Assert.Equal(seeded ? 1L : 0L, rows.GetInt64(1));
        Assert.Equal(seeded ? 49L : 0L, rows.GetInt64(2));
        Assert.Equal(seeded ? 4L : 0L, rows.GetInt64(3));
        Assert.Equal(seeded ? 5L : 0L, rows.GetInt64(4));
        if (seeded)
        {
            Assert.Equal(4836.00m, rows.GetDecimal(5));
            Assert.Equal(-55.50m, rows.GetDecimal(6));
        }
    }
}
