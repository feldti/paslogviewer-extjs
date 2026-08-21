namespace PgDataViewer.Api.Models;

/// <summary>
/// Beschreibt eine Spalte der Datenbanktabelle: technischer Name, Anzeigetext
/// und Typklasse (steuert Filter-UI und SQL-Aufbau).
/// </summary>
public sealed class ColumnDefinition
{
    public ColumnDefinition(string name, string label, ColumnType type)
    {
        Name = name;
        Label = label;
        Type = type;
    }

    /// <summary>Exakter Spaltenname in der Datenbank.</summary>
    public string Name { get; }

    /// <summary>Anzeigename in der Weboberfläche.</summary>
    public string Label { get; }

    public ColumnType Type { get; }
}
