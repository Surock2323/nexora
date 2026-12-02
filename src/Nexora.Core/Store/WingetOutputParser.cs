namespace Nexora.Core.Store;

public sealed record WingetPackage(string Name, string Id, string Version, string Available, string Source);

/// <summary>Разбор текстовой таблицы winget (search / list / upgrade). Источник данных — реальный каталог winget.</summary>
public static class WingetOutputParser
{
    private static readonly string[] Headers = { "Name", "Id", "Version", "Available", "Match", "Source" };

    public static List<WingetPackage> Parse(string output)
    {
        var result = new List<WingetPackage>();
        var lines = output.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');

        int h = -1;
        for (int i = 0; i + 1 < lines.Length; i++)
        {
            var l = lines[i];
            if (l.StartsWith("Name", StringComparison.Ordinal) && l.Contains("Id") && lines[i + 1].StartsWith("---"))
            {
                h = i;
                break;
            }
        }
        if (h < 0) return result;

        var header = lines[h];
        var cols = new List<(string Name, int Idx)>();
        foreach (var n in Headers)
        {
            int idx = header.IndexOf(n, StringComparison.Ordinal);
            if (idx >= 0) cols.Add((n, idx));
        }
        cols = cols.OrderBy(c => c.Idx).ToList();

        for (int i = h + 2; i < lines.Length; i++)
        {
            var line = lines[i];
            if (string.IsNullOrWhiteSpace(line)) break;
            if (line.Length < cols.First(c => c.Name == "Id").Idx) continue;

            string Cell(string name)
            {
                int k = cols.FindIndex(c => c.Name == name);
                if (k < 0) return "";
                int start = cols[k].Idx;
                int end = k + 1 < cols.Count ? cols[k + 1].Idx : line.Length;
                if (start >= line.Length) return "";
                return line.Substring(start, Math.Min(end, line.Length) - start).Trim();
            }

            var id = Cell("Id");
            if (id.Length == 0) continue;
            result.Add(new WingetPackage(Cell("Name"), id, Cell("Version"), Cell("Available"), Cell("Source")));
        }
        return result;
    }
}
