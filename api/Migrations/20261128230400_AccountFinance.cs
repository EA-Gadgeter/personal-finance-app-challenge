using Finance.Api.Auth;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Finance.Api.Migrations;

[DbContext(typeof(AuthDbContext))]
[Migration("20261128230400_AccountFinance")]
public sealed class AccountFinance : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            ALTER TABLE "AspNetUsers" ADD COLUMN seeded boolean NOT NULL DEFAULT false;

            CREATE TABLE balances (
                owner_id text PRIMARY KEY REFERENCES "AspNetUsers" ("Id") ON DELETE CASCADE,
                current numeric NOT NULL,
                income numeric NOT NULL,
                expenses numeric NOT NULL
            );
            CREATE TABLE transactions (
                id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
                owner_id text NOT NULL REFERENCES "AspNetUsers" ("Id") ON DELETE CASCADE,
                avatar text NOT NULL,
                name text NOT NULL,
                category text NOT NULL,
                date timestamptz NOT NULL,
                amount numeric NOT NULL,
                recurring boolean NOT NULL
            );
            CREATE INDEX transactions_owner_date_idx ON transactions (owner_id, date DESC, id);
            CREATE TABLE budgets (
                id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
                owner_id text NOT NULL REFERENCES "AspNetUsers" ("Id") ON DELETE CASCADE,
                category text NOT NULL,
                maximum numeric NOT NULL,
                theme text NOT NULL,
                UNIQUE (owner_id, category)
            );
            CREATE TABLE pots (
                id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
                owner_id text NOT NULL REFERENCES "AspNetUsers" ("Id") ON DELETE CASCADE,
                name text NOT NULL,
                target numeric NOT NULL,
                total numeric NOT NULL,
                theme text NOT NULL
            );
            CREATE INDEX pots_owner_idx ON pots (owner_id);
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            DROP TABLE pots, budgets, transactions, balances;
            ALTER TABLE "AspNetUsers" DROP COLUMN seeded;
            """);
    }
}
