using System.Net;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using LeagueApi.Auth;
using LeagueApi.Data;
using LeagueApi.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

// ---------- Database ----------
// SQLite file Database/league.db, created by Database/00_run_all.sql.
builder.Services.AddDbContext<LeagueDbContext>(options =>
    options.UseSqlite(BuildLeagueConnectionString(builder.Configuration, builder.Environment)));

// ---------- Sign-in (ASP.NET Identity + cookie) ----------
builder.Services.AddAuthentication(IdentityConstants.ApplicationScheme)
    .AddIdentityCookies();

builder.Services.AddIdentityCore<IdentityUser>(options =>
    {
        // The email address is the user name. No confirmation emails are sent (private site, invite-only).
        options.User.RequireUniqueEmail = true;
        options.SignIn.RequireConfirmedAccount = false;

        // Long passwords instead of character-class rules.
        options.Password.RequiredLength = 10;
        options.Password.RequireDigit = false;
        options.Password.RequireLowercase = false;
        options.Password.RequireUppercase = false;
        options.Password.RequireNonAlphanumeric = false;

        // Lock the account for 15 minutes after 5 wrong passwords in a row.
        options.Lockout.MaxFailedAccessAttempts = 5;
        options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
        options.Lockout.AllowedForNewUsers = true;
    })
    .AddRoles<IdentityRole>()
    .AddEntityFrameworkStores<LeagueDbContext>()
    .AddSignInManager()
    .AddDefaultTokenProviders();   // password reset links made on the Admin page (valid 1 day, used once)

// Re-check each sign-in cookie against the database every minute (default 30), so an admin's changes reach people
// quickly: a deleted account or "sign out everywhere" ends their session, and a new or removed admin role applies.
builder.Services.Configure<SecurityStampValidatorOptions>(o => o.ValidationInterval = TimeSpan.FromMinutes(1));

builder.Services.ConfigureApplicationCookie(options =>
{
    options.Cookie.Name = "league.auth";
    options.Cookie.HttpOnly = true;                       // not readable from JavaScript
    options.Cookie.SameSite = SameSiteMode.Strict;        // never sent by other sites (CSRF protection)
    // Only sent over https on the server. Development runs on plain http (Vite proxies /api), so it can't insist there.
    options.Cookie.SecurePolicy = builder.Environment.IsDevelopment()
        ? CookieSecurePolicy.SameAsRequest
        : CookieSecurePolicy.Always;
    options.ExpireTimeSpan = TimeSpan.FromDays(30);
    options.SlidingExpiration = true;

    // This is an API: answer 401 / 403 instead of redirecting to a login page.
    options.Events.OnRedirectToLogin = context =>
    {
        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
        return Task.CompletedTask;
    };
    options.Events.OnRedirectToAccessDenied = context =>
    {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        return Task.CompletedTask;
    };
});

// Keys that encrypt the sign-in cookie. Stored on disk so people stay signed in across API restarts.
builder.Services.AddDataProtection()
    .SetApplicationName("LeagueApi")
    .PersistKeysToFileSystem(new DirectoryInfo(ResolvePath(
        builder.Configuration["DataProtection:KeysPath"] ?? "App_Data/keys", builder.Environment)));

// Private site: every endpoint needs a signed-in user unless it is marked [AllowAnonymous].
builder.Services.AddAuthorizationBuilder()
    .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());

// Behind a reverse proxy (Caddy, nginx …) that handles https: take the visitor's IP address and "https" from the
// proxy's X-Forwarded-* headers, so rate limits count each visitor and https redirects don't loop. Only a proxy on this
// machine is trusted, unless ReverseProxy:Address names the proxy's IP (e.g. another container on the home server).
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    if (builder.Configuration["ReverseProxy:Address"] is { Length: > 0 } proxy)
        options.KnownProxies.Add(IPAddress.Parse(proxy));
});

// Slow down password and invite-code guessing: 10 attempts per minute per IP address on sign-in and register.
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy(RateLimitPolicies.Auth, context =>
        RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1) }));
    // The invite landing page looks up its code once per visit: a little more room, still too slow to guess codes.
    options.AddPolicy(RateLimitPolicies.InvitePreview, context =>
        RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions { PermitLimit = 30, Window = TimeSpan.FromMinutes(1) }));
});

// ---------- League services ----------
builder.Services.AddSingleton(TimeProvider.System);          // the clock; tests swap in their own
builder.Services.AddScoped<CurrentPlayer>();
builder.Services.AddScoped<LeagueInvites>();               // invite status, joining from an invite, invite notifications
builder.Services.AddScoped<MatchWorkflow>();
builder.Services.AddSingleton<PhotoStorage>();                 // photos on disk: Photos:Path (default App_Data/photos)
builder.Services.AddScoped<BeforePhotoRequests>();
builder.Services.AddScoped<LeagueSchedule>();                  // starts and finishes leagues and phases on their dates
builder.Services.AddScoped<MatchPairing>();                    // pairs rounds by the league's plan (round robin, then Swiss), every minute
builder.Services.AddScoped<RoundStartNotices>();               // tells players about their game when its round starts
builder.Services.AddHostedService<LeagueJobsService>();      // every minute: schedule, before photos, pairing, round-start notices, no-show auto-confirm

// ---------- MVC ----------
builder.Services.AddControllers()
    // Send enums as text ("Active") instead of numbers.
    .AddJsonOptions(o => o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
// OpenAPI document at /openapi/v1.json in Development. https://aka.ms/aspnet/openapi
builder.Services.AddOpenApi();

var app = builder.Build();

// ---------- Pipeline ----------
app.UseForwardedHeaders();   // first, so everything after sees the visitor's address and scheme

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi().AllowAnonymous();
}
else
{
    // In development the Vue dev server proxies /api to plain http, so only redirect to https outside development.
    app.UseHttpsRedirection();
}

app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();

app.MapControllers();

// The database must have the schema this API was built for; then the admin role + first-run admin invite (see
// Auth/FirstRunSetup.cs).
await using (var scope = app.Services.CreateAsyncScope())
{
    if (await scope.ServiceProvider.GetRequiredService<LeagueDbContext>().SchemaProblemAsync() is string problem)
        throw new InvalidOperationException(problem);
    var registerPageUrl = app.Configuration["Site:RegisterPageUrl"] ?? "http://localhost:5173/register";
    await FirstRunSetup.RunAsync(scope.ServiceProvider, registerPageUrl);
}

app.Run();

// Reads ConnectionStrings:League and makes a relative file path relative to the project folder
// (so it works no matter which folder the API is started from).
static string BuildLeagueConnectionString(IConfiguration configuration, IHostEnvironment environment)
{
    var connectionString = configuration.GetConnectionString("League")
        ?? throw new InvalidOperationException("Connection string 'League' is missing from appsettings.json.");

    var csb = new SqliteConnectionStringBuilder(connectionString);
    csb.DataSource = ResolvePath(csb.DataSource, environment);

    // ReadWrite (not ReadWriteCreate): fail if the database file is missing instead of silently creating an empty one.
    csb.Mode = SqliteOpenMode.ReadWrite;
    csb.ForeignKeys = true;
    return csb.ToString();
}

static string ResolvePath(string path, IHostEnvironment environment) =>
    Path.IsPathRooted(path) ? path : Path.GetFullPath(Path.Combine(environment.ContentRootPath, path));
