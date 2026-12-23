using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using System.Text;
using System.Text.Json.Serialization;

var b = Api.Create(args, "Auth");
b.Services.AddControllers().AddJsonOptions(o =>
    o.JsonSerializerOptions.UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow);
b.Services.AddDbContext<Database>(o => o.UseNpgsql(b.Configuration.Need("DB")));
b.Services.AddScoped<IPasswordHasher<Account>, PasswordHasher<Account>>();
b.Services.AddSingleton<MailQueue>();
var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(b.Configuration.Need("JWT_KEY")));
if (key.KeySize < 256) throw new Exception("JWT_KEY needs 32 bytes");
b.Services.AddSingleton(key);
b.Services.AddAuthentication("Bearer").AddJwtBearer(o =>
{
    o.MapInboundClaims = false;
    o.TokenValidationParameters = new()
    {
        ValidIssuer = "pulse", ValidAudience = "clients", IssuerSigningKey = key,
        ValidateIssuerSigningKey = true, ValidateLifetime = true, ClockSkew = TimeSpan.Zero,
        RoleClaimType = "role"
    };
    o.Events = new()
    {
        OnTokenValidated = async c =>
        {
            var db = c.HttpContext.RequestServices.GetRequiredService<Database>();
            var id = Guid.Parse(c.Principal!.FindFirst("sub")!.Value);
            var sid = Guid.Parse(c.Principal.FindFirst("sid")!.Value);
            var role = c.Principal.FindFirst("role")!.Value;
            if (!await db.Users.AnyAsync(u => u.Id == id && u.Confirmed && !u.Blocked && u.Role == role)
                || !await db.RefreshTokens.AnyAsync(s => s.Id == sid && s.UserId == id &&
                    !s.Revoked && s.Expires > DateTime.UtcNow))
                c.Fail("Inactive session");
        }
    };
});
b.Services.AddAuthorization(o =>
{
    o.AddPolicy("Staff", p => p.RequireRole("Admin","Moderator"));
    o.AddPolicy("AdminOnly", p => p.RequireRole("Admin"));
});
var app = b.Build();
using (var scope = app.Services.CreateScope())
    await scope.ServiceProvider.GetRequiredService<Database>().Database.MigrateAsync();
app.Setup();
app.UseAuthentication();
app.UseAuthorization();
app.UseDefaultFiles();
app.UseStaticFiles();
app.Run();
