using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

[DbContext(typeof(Database))]
[Migration("20261214000000_Initial")]
public class Initial : Migration
{
    protected override void Up(MigrationBuilder m) => m.Sql("""
        CREATE TABLE "Roles" ("Name" text PRIMARY KEY);
        INSERT INTO "Roles" VALUES ('Listener'), ('Artist'), ('Moderator'), ('Admin');
        CREATE TABLE "Users" (
            "Id" uuid PRIMARY KEY, "Email" text UNIQUE NOT NULL, "PasswordHash" text NOT NULL,
            "Role" text NOT NULL REFERENCES "Roles"("Name"),
            "Confirmed" boolean NOT NULL, "Blocked" boolean NOT NULL,
            "ConfirmHash" text, "ResetHash" text, "ConfirmUntil" timestamptz NOT NULL,
            "ResetUntil" timestamptz NOT NULL, "Version" uuid NOT NULL
        );
        CREATE TABLE "RefreshTokens" (
            "Id" uuid PRIMARY KEY, "UserId" uuid NOT NULL REFERENCES "Users"("Id") ON DELETE CASCADE,
            "Hash" text UNIQUE NOT NULL, "Expires" timestamptz NOT NULL, "Revoked" boolean NOT NULL
        );
        CREATE INDEX ix_sessions_user ON "RefreshTokens"("UserId");
        """);

    protected override void Down(MigrationBuilder m) =>
        m.Sql("""DROP TABLE "RefreshTokens", "Users", "Roles";""");
}
