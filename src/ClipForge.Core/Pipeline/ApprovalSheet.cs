using System.Text;

namespace ClipForge.Core.Pipeline;

/// <summary>One line of APROVACAO.csv as the approver left it (title, caption and hashtags may have been edited).</summary>
public sealed record ApprovalRow(int Rank, string FileName, string Title, string Hook, string Caption, IReadOnlyList<string> Hashtags, string Decision)
{
    /// <summary>Only an explicit "ok" approves. Empty, "ajustar" or anything else does not.</summary>
    public bool IsApproved => Decision.Trim().Equals("ok", StringComparison.OrdinalIgnoreCase);

    /// <summary>A claim still marked [A CONFIRMAR] blocks publishing even if someone typed ok.</summary>
    public bool HasPendingClaim =>
        Title.Contains(ClipManifest.ToConfirmMarker, StringComparison.OrdinalIgnoreCase) ||
        Caption.Contains(ClipManifest.ToConfirmMarker, StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// Reads APROVACAO.csv back after the approver edited it. Tolerates what Excel does to it: UTF-8 with or without BOM
/// or Windows-1252 ("CSV separado por virgulas"), ';' or ',' as separator, quoted cells with line breaks.
/// </summary>
public static class ApprovalSheet
{
    public static IReadOnlyList<ApprovalRow> Read(string path) => Parse(Decode(File.ReadAllBytes(path)));

    public static string Decode(byte[] bytes)
    {
        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
            return Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
        try
        {
            return new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(bytes);
        }
        catch (DecoderFallbackException)
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            return Encoding.GetEncoding(1252).GetString(bytes);
        }
    }

    public static IReadOnlyList<ApprovalRow> Parse(string text)
    {
        var firstLine = text.Split('\n', 2)[0];
        var separator = firstLine.Count(c => c == ';') >= firstLine.Count(c => c == ',') ? ';' : ',';
        var records = SplitRecords(text, separator);
        if (records.Count == 0) return [];

        var header = records[0].Select(h => h.Trim().ToLowerInvariant()).ToList();
        int Col(string prefix)
        {
            var i = header.FindIndex(h => h.StartsWith(prefix, StringComparison.Ordinal));
            return i >= 0 ? i : throw new FormatException($"APROVACAO.csv sem a coluna '{prefix}'.");
        }

        int rank = Col("corte"), file = Col("arquivo"), title = Col("titulo"), hook = Col("frase_gancho"),
            caption = Col("legenda"), tags = Col("hashtags"), decision = Col("decisao");

        var rows = new List<ApprovalRow>();
        foreach (var r in records.Skip(1))
        {
            string Cell(int i) => i < r.Count ? r[i].Trim() : "";
            if (!int.TryParse(Cell(rank), out var n)) continue; // blank or junk lines Excel may add
            rows.Add(new ApprovalRow(
                n, Cell(file), Cell(title), Cell(hook), Cell(caption),
                Cell(tags).Split([' ', ','], StringSplitOptions.RemoveEmptyEntries).Select(t => t.TrimStart('#')).Where(t => t.Length > 0).ToList(),
                Cell(decision)));
        }
        return rows;
    }

    private static List<List<string>> SplitRecords(string text, char separator)
    {
        var records = new List<List<string>>();
        var record = new List<string>();
        var cell = new StringBuilder();
        var quoted = false;

        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (quoted)
            {
                if (c == '"' && i + 1 < text.Length && text[i + 1] == '"') { cell.Append('"'); i++; }
                else if (c == '"') quoted = false;
                else if (c != '\r') cell.Append(c); // Excel writes CRLF inside quoted cells too

            }
            else if (c == '"') quoted = true;
            else if (c == separator) { record.Add(cell.ToString()); cell.Clear(); }
            else if (c == '\n')
            {
                record.Add(cell.ToString()); cell.Clear();
                records.Add(record); record = [];
            }
            else if (c != '\r') cell.Append(c);
        }

        if (cell.Length > 0 || record.Count > 0) { record.Add(cell.ToString()); records.Add(record); }
        return records;
    }
}
