using Microsoft.EntityFrameworkCore;

public class Account
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Email { get; set; } = "";
    public string PasswordHash { get; set; } = "";
    public string Role { get; set; } = "Listener";
    public bool Confirmed { get; set; }
    public bool Blocked { get; set; }
    public string? ConfirmHash { get; set; }
    public string? ResetHash { get; set; }
    public DateTime ConfirmUntil { get; set; } = DateTime.UnixEpoch;
    public DateTime ResetUntil { get; set; } = DateTime.UnixEpoch;
    public Guid Version { get; set; } = Guid.NewGuid();
}

public class Session
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public string Hash { get; set; } = "";
    public DateTime Expires { get; set; }
    public bool Revoked { get; set; }
}

public class Database(DbContextOptions<Database> options) : DbContext(options)
{
    public DbSet<Account> Users => Set<Account>();
    public DbSet<Session> RefreshTokens => Set<Session>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<Account>().Property(u => u.Version).IsConcurrencyToken();
        b.Entity<Session>().Property(s => s.Revoked).IsConcurrencyToken();
    }
}
