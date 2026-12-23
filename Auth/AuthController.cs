using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using System.ComponentModel.DataAnnotations;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;

public record EmailRequest([EmailAddress, MaxLength(254)] string Email);
public record Credentials([EmailAddress, MaxLength(254)] string Email,
    [StringLength(128, MinimumLength = 8)] string Password);
public record TokenRequest([StringLength(64, MinimumLength = 64)] string Token);
public record ResetRequest([StringLength(64, MinimumLength = 64)] string Token,
    [StringLength(128, MinimumLength = 8)] string Password);
public record Tokens(string AccessToken, string RefreshToken, int ExpiresIn);
public record Profile(Guid Id, string Email, string Role, bool Blocked);

[ApiController, Route("auth")]
public class AuthController(Database db, IPasswordHasher<Account> passwords,
    SymmetricSecurityKey key, MailQueue mail) : ControllerBase
{
    static string RandomToken() => Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
    static string Hash(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
    static string Normalize(string email) => email.Trim().ToLowerInvariant();
    Guid CurrentId => Guid.Parse(User.FindFirstValue("sub")!);

    [HttpPost("register"), EnableRateLimiting("limited")]
    public async Task<IActionResult> Register(Credentials input)
    {
        var user = new Account { Email = Normalize(input.Email) };
        if (await db.Users.AnyAsync(u => u.Email == user.Email)) return Conflict();
        user.PasswordHash = passwords.HashPassword(user, input.Password);
        db.Users.Add(user);
        return await Send(user, false);
    }

    [HttpPost("resend"), EnableRateLimiting("limited")]
    public async Task<IActionResult> Resend(EmailRequest input)
    {
        var user = await db.Users.SingleOrDefaultAsync(u => u.Email == Normalize(input.Email));
        if (user == null || user.Blocked || user.Confirmed) return Accepted();
        return await Send(user, false);
    }

    [HttpPost("forgot"), EnableRateLimiting("limited")]
    public async Task<IActionResult> Forgot(EmailRequest input)
    {
        var user = await db.Users.SingleOrDefaultAsync(u => u.Email == Normalize(input.Email));
        if (user == null || user.Blocked || !user.Confirmed) return Accepted();
        return await Send(user, true);
    }

    async Task<IActionResult> Send(Account user, bool reset)
    {
        var token = RandomToken();
        if (reset)
        {
            user.ResetHash = Hash(token);
            user.ResetUntil = DateTime.UtcNow.AddMinutes(20);
        }
        else
        {
            user.ConfirmHash = Hash(token);
            user.ConfirmUntil = DateTime.UtcNow.AddHours(1);
        }
        user.Version = Guid.NewGuid();
        try { await db.SaveChangesAsync(); }
        catch (DbUpdateConcurrencyException) { return Conflict(); }
        catch (DbUpdateException e) when (e.InnerException is Npgsql.PostgresException { SqlState: "23505" })
        { return Conflict(); }
        if (!mail.Publish(user.Email, reset, token))
            return Problem(statusCode:503, title:"Retry via resend or forgot");
        return Accepted();
    }

    [HttpPost("confirm"), EnableRateLimiting("limited")]
    public async Task<IActionResult> Confirm(TokenRequest input)
    {
        var hash = Hash(input.Token);
        var count = await db.Users.Where(u => !u.Blocked && !u.Confirmed && u.ConfirmHash == hash &&
            u.ConfirmUntil > DateTime.UtcNow).ExecuteUpdateAsync(s => s
                .SetProperty(u => u.Confirmed, true).SetProperty(u => u.ConfirmHash, (string?)null)
                .SetProperty(u => u.Version, Guid.NewGuid()));
        return count == 1 ? NoContent() : BadRequest();
    }

    [HttpPost("reset"), EnableRateLimiting("limited")]
    public async Task<IActionResult> Reset(ResetRequest input)
    {
        var hash = Hash(input.Token);
        var user = await db.Users.SingleOrDefaultAsync(u => !u.Blocked && u.ResetHash == hash &&
            u.ResetUntil > DateTime.UtcNow);
        if (user == null) return BadRequest();
        user.PasswordHash = passwords.HashPassword(user, input.Password);
        user.ResetHash = null;
        return await SaveAndRevoke(user);
    }

    [HttpPost("login"), EnableRateLimiting("limited")]
    public async Task<ActionResult<Tokens>> Login(Credentials input)
    {
        var user = await db.Users.SingleOrDefaultAsync(u => u.Email == Normalize(input.Email));
        if (user == null || passwords.VerifyHashedPassword(user, user.PasswordHash, input.Password)
            == PasswordVerificationResult.Failed) return Unauthorized();
        if (user.Blocked || !user.Confirmed) return Forbid();
        return await Issue(user);
    }

    [HttpPost("refresh"), EnableRateLimiting("limited")]
    public async Task<ActionResult<Tokens>> Refresh(TokenRequest input)
    {
        var hash = Hash(input.Token);
        var old = await db.RefreshTokens.SingleOrDefaultAsync(s => s.Hash == hash &&
            !s.Revoked && s.Expires > DateTime.UtcNow);
        if (old == null) return Unauthorized();
        var user = await db.Users.SingleAsync(u => u.Id == old.UserId);
        if (user.Blocked || !user.Confirmed) return Unauthorized();
        old.Revoked = true;
        return await Issue(user);
    }

    async Task<ActionResult<Tokens>> Issue(Account user)
    {
        var token = RandomToken();
        var session = new Session { UserId = user.Id, Hash = Hash(token), Expires = DateTime.UtcNow.AddDays(7) };
        db.RefreshTokens.Add(session);
        user.Version = Guid.NewGuid();
        try { await db.SaveChangesAsync(); }
        catch (DbUpdateConcurrencyException) { return Unauthorized(); }
        var claims = new[] { new Claim("sub", user.Id.ToString()), new Claim("sid", session.Id.ToString()),
            new Claim("role", user.Role) };
        var jwt = new JwtSecurityToken("pulse", "clients", claims, expires:DateTime.UtcNow.AddMinutes(15),
            signingCredentials:new SigningCredentials(key, SecurityAlgorithms.HmacSha256));
        return new Tokens(new JwtSecurityTokenHandler().WriteToken(jwt), token, 900);
    }

    [HttpPost("logout"), Authorize]
    public async Task<IActionResult> Logout()
    {
        var sid = Guid.Parse(User.FindFirstValue("sid")!);
        await db.RefreshTokens.Where(s => s.Id == sid).ExecuteUpdateAsync(x => x.SetProperty(s => s.Revoked,true));
        return NoContent();
    }

    [HttpGet("me"), Authorize]
    public Task<Profile> Me() => db.Users.Where(u => u.Id == CurrentId)
        .Select(u => new Profile(u.Id, u.Email, u.Role, u.Blocked)).SingleAsync();

    [HttpGet("users"), Authorize(Policy = "Staff")]
    public async Task<ActionResult<List<Profile>>> Users([Range(1,1000000)] int page = 1,
        [Range(1,100)] int pageSize = 20) =>
        await db.Users.OrderBy(u => u.Id).Skip((page-1)*pageSize).Take(pageSize)
            .Select(u => new Profile(u.Id, u.Email, u.Role, u.Blocked)).ToListAsync();

    [HttpPut("users/{id:guid}/block"), Authorize(Policy = "AdminOnly")]
    public async Task<IActionResult> Block(Guid id, [FromQuery, Microsoft.AspNetCore.Mvc.ModelBinding.BindRequired] bool blocked)
    {
        var user = await db.Users.FindAsync(id);
        if (user == null) return NotFound();
        if (id == CurrentId || user.Role == "Admin") return Forbid();
        user.Blocked = blocked;
        user.ResetHash = null;
        return await SaveAndRevoke(user);
    }

    async Task<IActionResult> SaveAndRevoke(Account user)
    {
        await using var tx = await db.Database.BeginTransactionAsync();
        user.Version = Guid.NewGuid();
        try { await db.SaveChangesAsync(); }
        catch (DbUpdateConcurrencyException) { return Conflict(); }
        await db.RefreshTokens.Where(s => s.UserId == user.Id).ExecuteUpdateAsync(x => x.SetProperty(s => s.Revoked,true));
        await tx.CommitAsync();
        return NoContent();
    }
}
