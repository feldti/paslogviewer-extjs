using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using Npgsql;
using NpgsqlTypes;
using PgDataViewer.Api.Models;

namespace PgDataViewer.Api.Services;

public sealed class QueryResult
{
    public required IReadOnlyList<string> Columns { get; init; }
    public required IReadOnlyList<object?[]> Rows { get; init; }
    public required int Limit { get; init; }
    public required bool HasMore { get; init; }
    public required DateTimeOffset GeneratedAtUtc { get; init; }
}

/// <summary>
/// Baut aus den Query-Filterparametern eines Viewer-Fensters dynamisch eine
/// rein lesende, parametrisierte SQL-Abfrage gegen die eine konfigurierte
/// Tabelle und führt sie aus. Es werden ausschließlich SELECT-Statements
/// erzeugt; Tabellen-/Spaltennamen stammen aus der festen Konfiguration
/// bzw. dem festen Schema (TableSchema), niemals aus Nutzereingaben.
/// </summary>
public sealed class DataQueryService
{
    private static readonly Regex NumericRangeRegex = new(@"^(-?\d+)\s*-\s*(-?\d+)$", RegexOptions.Compiled);
    private static readonly Regex NumericOpRegex = new(@"^(>=|<=|>|<|=)?\s*(-?\d+)$", RegexOptions.Compiled);
    private static readonly Regex IdentifierRegex = new(@"^[A-Za-z_][A-Za-z0-9_]*$", RegexOptions.Compiled);

    private readonly string _connectionString;
    private readonly string _qualifiedTableName;
    private readonly AppOptions _options;

    public DataQueryService(IConfiguration configuration, IOptions<AppOptions> options)
    {
        _options = options.Value;

        _connectionString = configuration.GetConnectionString("Postgres")
            ?? throw new InvalidOperationException(
                "Kein Connection-String 'ConnectionStrings:Postgres' konfiguriert.");

        _qualifiedTableName = BuildQualifiedTableName(_options.TableName);
    }

    /// <summary>Prüft, ob die Datenbank aktuell erreichbar ist (für die Startseite).</summary>
    public async Task<bool> CanConnectAsync(CancellationToken ct)
    {
        try
        {
            await using var conn = new NpgsqlConnection(_connectionString);
            await conn.OpenAsync(ct);
            await using var cmd = new NpgsqlCommand("SELECT 1", conn);
            await cmd.ExecuteScalarAsync(ct);
            return true;
        }
        catch
        {
            return false;
        }
    }

    public async Task<QueryResult> GetRowsAsync(IQueryCollection query, int requestedLimit, CancellationToken ct)
    {
        int limit = Math.Clamp(requestedLimit, 1, _options.MaxRowLimit);

        var whereClauses = new List<string>();
        var parameters = new List<NpgsqlParameter>();
        int paramIndex = 0;

        foreach (ColumnDefinition col in TableSchema.Columns)
        {
            switch (col.Type)
            {
                case ColumnType.Text:
                    AddTextFilter(col.Name, query[col.Name], castToText: false, whereClauses, parameters, ref paramIndex);
                    break;
                case ColumnType.Jsonb:
                    AddTextFilter(col.Name, query[col.Name], castToText: true, whereClauses, parameters, ref paramIndex);
                    break;
                case ColumnType.Integer:
                case ColumnType.BigInt:
                    AddNumericFilter(col.Name, query[col.Name], whereClauses, parameters, ref paramIndex);
                    break;
                case ColumnType.Boolean:
                    AddBooleanFilter(col.Name, query[col.Name], whereClauses, parameters, ref paramIndex);
                    break;
                case ColumnType.TimestampTz:
                    AddTimestampFilter(col.Name, query[col.Name + "_from"], query[col.Name + "_to"], whereClauses, parameters, ref paramIndex);
                    break;
            }
        }

        string where = whereClauses.Count > 0 ? "WHERE " + string.Join(" AND ", whereClauses) : string.Empty;
        string columnList = string.Join(", ", TableSchema.Columns.Select(c => Quote(c.Name)));
        string sql =
            $"SELECT {columnList} FROM {_qualifiedTableName} {where} " +
            $"ORDER BY {Quote(TableSchema.OrderColumn)} DESC LIMIT @__limit";

        await using var conn = new NpgsqlConnection(_connectionString);
        await conn.OpenAsync(ct);

        await using var cmd = new NpgsqlCommand(sql, conn);
        foreach (var p in parameters)
        {
            cmd.Parameters.Add(p);
        }
        cmd.Parameters.Add(new NpgsqlParameter("__limit", NpgsqlDbType.Integer) { Value = limit });

        var rows = new List<object?[]>();
        await using (var reader = await cmd.ExecuteReaderAsync(ct))
        {
            int[] ordinals = TableSchema.Columns.Select(c => reader.GetOrdinal(c.Name)).ToArray();
            while (await reader.ReadAsync(ct))
            {
                var values = new object?[TableSchema.Columns.Count];
                for (int i = 0; i < TableSchema.Columns.Count; i++)
                {
                    values[i] = reader.IsDBNull(ordinals[i])
                        ? null
                        : ReadValue(reader, ordinals[i], TableSchema.Columns[i].Type);
                }
                rows.Add(values);
            }
        }

        return new QueryResult
        {
            Columns = TableSchema.Columns.Select(c => c.Name).ToList(),
            Rows = rows,
            Limit = limit,
            HasMore = rows.Count >= limit,
            GeneratedAtUtc = DateTimeOffset.UtcNow,
        };
    }

    private static object? ReadValue(NpgsqlDataReader reader, int ordinal, ColumnType type) => type switch
    {
        ColumnType.Integer => reader.GetInt32(ordinal),
        ColumnType.BigInt => reader.GetInt64(ordinal),
        ColumnType.Boolean => reader.GetBoolean(ordinal),
        ColumnType.TimestampTz => reader.GetFieldValue<DateTimeOffset>(ordinal).ToString("o", CultureInfo.InvariantCulture),
        _ => reader.GetValue(ordinal)?.ToString(),
    };

    private static void AddTextFilter(
        string column, string? raw, bool castToText,
        List<string> where, List<NpgsqlParameter> pars, ref int idx)
    {
        if (string.IsNullOrEmpty(raw))
        {
            return;
        }

        string p = $"p{idx++}";
        string columnExpr = castToText ? $"{Quote(column)}::text" : Quote(column);
        where.Add($"{columnExpr} ILIKE @{p} ESCAPE '\\'");
        pars.Add(new NpgsqlParameter(p, "%" + EscapeLike(raw) + "%"));
    }

    private static void AddNumericFilter(
        string column, string? raw,
        List<string> where, List<NpgsqlParameter> pars, ref int idx)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return;
        }

        raw = raw.Trim();

        Match rangeMatch = NumericRangeRegex.Match(raw);
        if (rangeMatch.Success &&
            long.TryParse(rangeMatch.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out long lo) &&
            long.TryParse(rangeMatch.Groups[2].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out long hi))
        {
            if (lo > hi)
            {
                (lo, hi) = (hi, lo);
            }
            string p1 = $"p{idx++}";
            string p2 = $"p{idx++}";
            where.Add($"{Quote(column)} BETWEEN @{p1} AND @{p2}");
            pars.Add(new NpgsqlParameter(p1, lo));
            pars.Add(new NpgsqlParameter(p2, hi));
            return;
        }

        Match opMatch = NumericOpRegex.Match(raw);
        if (opMatch.Success &&
            long.TryParse(opMatch.Groups[2].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out long val))
        {
            string op = opMatch.Groups[1].Success ? opMatch.Groups[1].Value : "=";
            string p = $"p{idx++}";
            where.Add($"{Quote(column)} {op} @{p}");
            pars.Add(new NpgsqlParameter(p, val));
        }
        // Ungültige Eingaben werden stillschweigend ignoriert (kein Filter für diese Spalte).
    }

    private static void AddBooleanFilter(
        string column, string? raw,
        List<string> where, List<NpgsqlParameter> pars, ref int idx)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return;
        }

        if (bool.TryParse(raw, out bool val))
        {
            string p = $"p{idx++}";
            where.Add($"{Quote(column)} = @{p}");
            pars.Add(new NpgsqlParameter(p, val));
        }
    }

    private static void AddTimestampFilter(
        string column, string? fromRaw, string? toRaw,
        List<string> where, List<NpgsqlParameter> pars, ref int idx)
    {
        if (TryParseLocalDateTime(fromRaw, out DateTimeOffset from))
        {
            string p = $"p{idx++}";
            where.Add($"{Quote(column)} >= @{p}");
            pars.Add(new NpgsqlParameter(p, from));
        }

        if (TryParseLocalDateTime(toRaw, out DateTimeOffset to))
        {
            string p = $"p{idx++}";
            where.Add($"{Quote(column)} <= @{p}");
            pars.Add(new NpgsqlParameter(p, to));
        }
    }

    private static bool TryParseLocalDateTime(string? raw, out DateTimeOffset result)
    {
        result = default;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return false;
        }

        if (!DateTime.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out DateTime dt))
        {
            return false;
        }

        // Eingabe aus <input type="datetime-local"> hat keine Zeitzone; wir interpretieren
        // sie als lokale Zeit des Servers (in der Regel dieselbe Zeitzone wie die Nutzer).
        var unspecified = DateTime.SpecifyKind(dt, DateTimeKind.Unspecified);
        TimeSpan offset = TimeZoneInfo.Local.GetUtcOffset(unspecified);
        result = new DateTimeOffset(unspecified, offset);
        return true;
    }

    private static string EscapeLike(string input) =>
        input.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");

    private static string Quote(string identifier) =>
        "\"" + identifier.Replace("\"", "\"\"") + "\"";

    private static string BuildQualifiedTableName(string tableName)
    {
        if (string.IsNullOrWhiteSpace(tableName))
        {
            throw new InvalidOperationException("TableName ist nicht konfiguriert.");
        }

        string[] parts = tableName.Split('.');
        if (parts.Length is < 1 or > 2 || parts.Any(p => !IdentifierRegex.IsMatch(p)))
        {
            throw new InvalidOperationException(
                $"Ungültiger TableName '{tableName}'. Erlaubt sind Bezeichner wie 'meine_tabelle' " +
                "oder 'schema.meine_tabelle' (Buchstaben, Ziffern, Unterstrich, nicht mit Ziffer beginnend).");
        }

        return string.Join(".", parts.Select(Quote));
    }
}
