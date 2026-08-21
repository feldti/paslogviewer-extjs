using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Options;
using PgDataViewer.Api.Models;
using PgDataViewer.Api.Services;

// ---------------------------------------------------------------------
// CLI-Hilfsbefehl zum Erzeugen eines Passwort-Hashes, z. B.:
//   dotnet PgDataViewer.Api.dll hash-password "MeinSicheresPasswort"
// Der ausgegebene Wert gehört in appsettings.json unter AppAuth:PasswordHash
// (oder in die Umgebungsvariable AppAuth__PasswordHash).
// ---------------------------------------------------------------------
if (args.Length >= 1 && string.Equals(args[0], "hash-password", StringComparison.OrdinalIgnoreCase))
{
    if (args.Length < 2 || string.IsNullOrEmpty(args[1]))
    {
        Console.Error.WriteLine("Verwendung: dotnet PgDataViewer.Api.dll hash-password <Passwort>");
        return 1;
    }

    string hash = PasswordHasher.HashPassword(args[1]);
    Console.WriteLine(hash);
    return 0;
}

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOptions<AppOptions>()
    .Bind(builder.Configuration)
    .ValidateOnStart();

builder.Services.AddScoped<DataQueryService>();

// Reines API-Backend (keine Razor Pages / kein serverseitiges Rendering) –
// das Frontend ist die statische ExtJS-Single-Page-App unter wwwroot/.
// Jede nicht angemeldete Anfrage an /api/* bekommt konsequent 401 statt
// eines Redirects auf eine Login-*Seite* – die SPA entscheidet selbst
// (via GET /api/auth/session), ob sie die Login-Ansicht zeigt.
builder.Services
    .AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.ExpireTimeSpan = TimeSpan.FromHours(12);
        options.SlidingExpiration = true;
        options.Cookie.Name = "PgDataViewer.Auth";
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Strict;
        // Läuft die Anwendung hinter einem HTTPS-Reverse-Proxy (empfohlen), sorgt
        // UseForwardedHeaders (unten) dafür, dass Request.IsHttps korrekt erkannt wird.
        options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;

        // Es gibt hier keine serverseitig gerenderten, geschützten Seiten –
        // jede Auth-Ablehnung (fehlender/abgelaufener Cookie) liefert 401,
        // die SPA reagiert darauf selbst (siehe app.js).
        options.Events.OnRedirectToLogin = ctx =>
        {
            ctx.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return Task.CompletedTask;
        };
        options.Events.OnRedirectToAccessDenied = ctx =>
        {
            ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
            return Task.CompletedTask;
        };
    });

builder.Services.AddAuthorization();

var app = builder.Build();

// Validiert beim Start, dass ein Benutzername/Passwort-Hash konfiguriert ist,
// statt erst beim ersten Login-Versuch mit einer kryptischen Fehlermeldung zu scheitern.
var appOptions = app.Services.GetRequiredService<IOptions<AppOptions>>().Value;
if (string.IsNullOrWhiteSpace(appOptions.AppAuth.Username) || string.IsNullOrWhiteSpace(appOptions.AppAuth.PasswordHash))
{
    string assemblyName = System.Reflection.Assembly.GetExecutingAssembly().GetName().Name + ".dll";
    app.Logger.LogError(
        "AppAuth:Username / AppAuth:PasswordHash ist nicht konfiguriert. " +
        "Hash mit 'dotnet {Assembly} hash-password <Passwort>' erzeugen und in appsettings.json eintragen.",
        assemblyName);
}

app.UseForwardedHeaders(new ForwardedHeadersOptions
{
    ForwardedHeaders = ForwardedHeaders.XForwardedFor
        | ForwardedHeaders.XForwardedProto
        | ForwardedHeaders.XForwardedPrefix
});

// Statische SPA-Dateien (login.html, index.html, app/*.js, ext/* SDK) –
// bewusst UNGESCHÜTZT, damit der Browser die (leere, ohne Session nutzlose)
// App-Hülle laden kann. Echte Daten gibt es ausschließlich über die unten
// mit RequireAuthorization() geschützten /api/*-Endpunkte. Alle Pfade in
// login.html/index.html/app.js sind bewusst RELATIV (kein führendes "/"),
// damit die App auch hinter einem Reverse-Proxy unter einem Unterpfad
// funktioniert, ohne PathBase-Handling im Frontend nachbilden zu müssen.
app.UseDefaultFiles();
app.UseStaticFiles();

app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();

// --- Auth-Endpunkte ------------------------------------------------------

app.MapPost("/api/auth/login", async (HttpContext http, LoginRequest req, IOptions<AppOptions> opts, ILoggerFactory lf) =>
{
    var auth = opts.Value.AppAuth;
    bool usernameOk = string.Equals(req.Username, auth.Username, StringComparison.Ordinal);
    bool passwordOk = PasswordHasher.Verify(req.Password ?? string.Empty, auth.PasswordHash);

    if (!usernameOk || !passwordOk)
    {
        // Konstante, kleine Verzögerung erschwert simples Durchprobieren geringfügig
        // und verrät nicht, ob Benutzername oder Passwort falsch war.
        await Task.Delay(400);
        lf.CreateLogger("Auth").LogWarning("Fehlgeschlagener Login-Versuch für Benutzername '{Username}'.", req.Username);
        return Results.Json(new { error = "Benutzername oder Passwort ist falsch." }, statusCode: StatusCodes.Status401Unauthorized);
    }

    var claims = new List<Claim> { new(ClaimTypes.Name, auth.Username) };
    var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
    var principal = new ClaimsPrincipal(identity);
    await http.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, principal,
        new AuthenticationProperties { IsPersistent = true });

    return Results.Json(new { username = auth.Username });
}).AllowAnonymous();

app.MapPost("/api/auth/logout", async (HttpContext http) =>
{
    await http.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
    return Results.Ok();
}).AllowAnonymous();

app.MapGet("/api/auth/session", (HttpContext http) =>
    Results.Json(new { username = http.User.Identity?.Name }))
    .RequireAuthorization();

// --- Schema-Endpunkt (Spaltenliste + UI-Konfiguration für die SPA) -------

app.MapGet("/api/schema", (IOptions<AppOptions> opts) =>
{
    var o = opts.Value;
    return Results.Json(new
    {
        tableName = o.TableName,
        defaultPageSize = o.DefaultPageSize,
        loadMoreStep = o.LoadMoreStep,
        maxRowLimit = o.MaxRowLimit,
        defaultRefreshSeconds = o.DefaultRefreshSeconds,
        orderColumn = TableSchema.OrderColumn,
        columns = TableSchema.Columns.Select(c => new { name = c.Name, label = c.Label, type = c.Type.ToString() })
    });
}).RequireAuthorization();

// --- Daten-Endpunkt (identisches Query-Parameter-Schema wie die Razor-Version) ---

app.MapGet("/api/data", async (
        HttpContext http,
        DataQueryService dataQueryService,
        ILoggerFactory loggerFactory,
        int? limit,
        CancellationToken ct) =>
    {
        try
        {
            var result = await dataQueryService.GetRowsAsync(http.Request.Query, limit ?? 200, ct);
            return Results.Json(result);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            loggerFactory.CreateLogger("Api.Data")
                .LogError(ex, "Fehler beim Ausführen der Datenbankabfrage.");
            return Results.Json(
                new { error = "Datenbankabfrage fehlgeschlagen. Bitte Verbindung/Konfiguration prüfen." },
                statusCode: StatusCodes.Status502BadGateway);
        }
    })
    .RequireAuthorization();

app.Run();
return 0;

sealed record LoginRequest([Required] string Username, [Required] string Password);
