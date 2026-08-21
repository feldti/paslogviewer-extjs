namespace PgDataViewer.Api.Models;

/// <summary>
/// Feste Beschreibung der (einzigen) Datentabelle, passend zu:
///
/// static string CreateDbTableName(string tableName)
/// {
///     return
///         "CREATE TABLE IF NOT EXISTS " + tableName + " (" +
///         "msgText          text," +
///         "msgLevel         int not null," +
///         "msgLevelInfo     text," +
///         "msgClientNr      int," +
///         "msgClientTS      timestamptz not null," +
///         "msgAppNr         int," +
///         "msgImportTS      timestamptz not null," +
///         "msgData          jsonb," +
///         "msgTopic         text," +
///         "msgSubTopic      text," +
///         "msgIntVal        bigint," +
///         "appStackName     text," +
///         "appLocation      text," +
///         "appName          text," +
///         "appProcessID     int," +
///         "appThreadName    text," +
///         "userName         text," +
///         "userSessionID    text," +
///         "userConnectionID text," +
///         "customerID       text," +
///         "msgDebug         boolean not null" +
///         ")";
/// }
///
/// Die Spaltenreihenfolge hier bestimmt auch die Anzeigereihenfolge im Viewer.
/// Da die Tabelle keine eindeutige ID-Spalte besitzt, wird für Sortierung und
/// "Mehr laden" ausschließlich msgImportTS (absteigend) verwendet.
///
/// WICHTIG zur Groß-/Kleinschreibung: Das obige CREATE TABLE verwendet
/// UNQUOTIERTE Bezeichner (kein "msgText", nur msgText). PostgreSQL faltet
/// unquotierte Bezeichner beim Anlegen IMMER auf Kleinschreibung – die
/// Spalten heißen in der echten Datenbank also tatsächlich msgtext,
/// msglevel, msgclientnr usw., nicht msgText/msgLevel/msgClientNr. Der
/// DataQueryService quotet Spaltennamen beim Abfragen (schützt vor
/// SQL-Injection über Bezeichner) – quotierte Bezeichner sind in PostgreSQL
/// aber case-sensitiv. Deshalb MUSS Name hier exakt der echten (klein-
/// geschriebenen) Spalte entsprechen, sonst schlägt die Abfrage mit
/// "column ... does not exist" fehl. Label bleibt bewusst schön lesbar
/// (Großschreibung) – das ist nur der Anzeigetext in der Oberfläche und hat
/// nichts mit dem echten Datenbank-Spaltennamen zu tun.
/// </summary>
public static class TableSchema
{
    public static readonly IReadOnlyList<ColumnDefinition> Columns = new List<ColumnDefinition>
    {
        new("msgclientts",      "Client-Zeitstempel", ColumnType.TimestampTz),
        new("msglevelinfo",     "Level-Info",         ColumnType.Text),
        new("msgtext",          "Nachricht",          ColumnType.Text),
        new("msgtopic",         "Topic",              ColumnType.Text),
        new("msgsubtopic",      "Sub-Topic",          ColumnType.Text),
        new("msgintval",        "Int-Wert",           ColumnType.BigInt),
        new("applocation",      "Ort",                ColumnType.Text),
        new("appname",          "Anwendung",          ColumnType.Text),
        new("appthreadname",    "Thread",             ColumnType.Text),
        new("username",         "Benutzer",           ColumnType.Text),
        new("usersessionid",    "Session-ID",         ColumnType.Text),
        new("userconnectionid", "Verbindungs-ID",     ColumnType.Text),
        new("customerid",       "Kunden-ID",          ColumnType.Text),
        new("msgimportts",      "Import-Zeitstempel", ColumnType.TimestampTz),
        new("msgdata",          "Daten (JSON)",       ColumnType.Jsonb),
        new("appstackname",     "Stack",              ColumnType.Text),
    };
    // Entfernt auf Wunsch: msglevel ("Level"), msgclientnr ("Client-Nr."),
    // msgappnr ("App-Nr."), appprocessid ("Prozess-ID"), msgdebug ("Debug").
    // Diese Spalten existieren weiterhin in der Datenbanktabelle, werden vom
    // Viewer aber weder angezeigt noch filterbar gemacht (SELECT-Liste in
    // DataQueryService leitet sich ausschließlich von dieser Liste ab).

    /// <summary>Name der Spalte, nach der absteigend sortiert und "nachgeladen" wird.</summary>
    public const string OrderColumn = "msgclientts";

    public static ColumnDefinition? Find(string name) =>
        Columns.FirstOrDefault(c => string.Equals(c.Name, name, StringComparison.Ordinal));
}
