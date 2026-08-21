namespace PgDataViewer.Api.Models;

/// <summary>
/// Bindung an den Wurzelbereich von appsettings.json (bzw. Umgebungsvariablen).
/// </summary>
public sealed class AppOptions
{
    /// <summary>Name der Tabelle in der PostgreSQL-Datenbank, die angezeigt wird.</summary>
    public string TableName { get; set; } = "log_messages";

    /// <summary>Anzahl Zeilen, die ein neu geöffnetes Fenster initial lädt.</summary>
    public int DefaultPageSize { get; set; } = 200;

    /// <summary>Zeilen, die pro Klick auf "Mehr laden" zusätzlich geladen werden.</summary>
    public int LoadMoreStep { get; set; } = 200;

    /// <summary>Obergrenze für die Zeilenanzahl, die ein Fenster insgesamt laden darf.</summary>
    public int MaxRowLimit { get; set; } = 5000;

    /// <summary>Default-Intervall (Sekunden) für den Autorefresh eines neuen Fensters.</summary>
    public int DefaultRefreshSeconds { get; set; } = 5;

    public AppAuthOptions AppAuth { get; set; } = new();
}

/// <summary>
/// Zugangsdaten des einzigen Benutzeraccounts der Anwendung.
/// Das Passwort wird nicht im Klartext gespeichert, sondern als gesalzener
/// PBKDF2-Hash (siehe Services/PasswordHasher.cs).
/// </summary>
public sealed class AppAuthOptions
{
    public string Username { get; set; } = "admin";

    /// <summary>
    /// Format: PBKDF2.{Iterationen}.{Salt-Base64}.{Hash-Base64}
    /// Wird mit "dotnet PgDataViewer.dll hash-password &lt;Passwort&gt;" erzeugt.
    /// </summary>
    public string PasswordHash { get; set; } = string.Empty;
}
