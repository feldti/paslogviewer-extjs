namespace PgDataViewer.Api.Models;

/// <summary>
/// Grobe Typklassen der Tabellenspalten, steuert sowohl die Darstellung
/// als auch die Art des Filter-Eingabefelds im Viewer.
/// </summary>
public enum ColumnType
{
    Text,
    Integer,
    BigInt,
    Boolean,
    TimestampTz,
    Jsonb
}
