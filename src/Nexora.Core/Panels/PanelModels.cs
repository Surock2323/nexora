using System.Text.Json;
using Nexora.Core.Actions;

namespace Nexora.Core.Panels;

public enum GridLayout { Grid2x2, Grid3x2, Grid4x2 }

public static class GridLayoutInfo
{
    public static int Columns(GridLayout l) => l switch { GridLayout.Grid2x2 => 2, GridLayout.Grid3x2 => 3, _ => 4 };
    public static int Rows(GridLayout l) => 2;
    public static int Capacity(GridLayout l) => Columns(l) * Rows(l); // 4 / 6 / 8
}

public sealed class PanelCell
{
    public int Index { get; set; }
    public Guid? ActionId { get; set; }
    public string? LabelOverride { get; set; }
    public string? IconOverride { get; set; }
    public string? ColorOverride { get; set; }
}

public sealed class PanelPage
{
    public string Title { get; set; } = "";
    public List<PanelCell> Cells { get; set; } = new();
}

public sealed class PanelDefinition
{
    public int SchemaVersion { get; set; } = 1;
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public GridLayout Layout { get; set; } = GridLayout.Grid3x2;
    public List<PanelPage> Pages { get; set; } = new() { new PanelPage { Title = "1" } };

    public PanelDefinition Copy(string newName)
    {
        var json = JsonSerializer.Serialize(this, NexoraJson.Options);
        var c = JsonSerializer.Deserialize<PanelDefinition>(json, NexoraJson.Options)!;
        c.Id = Guid.NewGuid();
        c.Name = newName;
        return c;
    }
}

public static class PanelValidator
{
    public const int MaxPages = 10;

    public static ValidationResult Validate(PanelDefinition p, ISet<Guid> knownActionIds)
    {
        var r = new ValidationResult();
        if (string.IsNullOrWhiteSpace(p.Name) || p.Name.Length > 60)
            r.Add(null, "Название панели должно быть от 1 до 60 символов.");
        if (!Enum.IsDefined(p.Layout))
        {
            r.Add(null, "Неизвестный размер сетки.");
            return r;
        }
        if (p.Pages.Count is 0 or > MaxPages)
            r.Add(null, $"Страниц должно быть от 1 до {MaxPages}.");

        int cap = GridLayoutInfo.Capacity(p.Layout);
        for (int i = 0; i < p.Pages.Count; i++)
        {
            var seen = new HashSet<int>();
            foreach (var c in p.Pages[i].Cells)
            {
                if (c.Index < 0 || c.Index >= cap)
                    r.Add(i, $"Страница {i + 1}: ячейка {c.Index} вне сетки (0..{cap - 1}).");
                else if (!seen.Add(c.Index))
                    r.Add(i, $"Страница {i + 1}: ячейка {c.Index} занята дважды.");
                if (c.ActionId is Guid id && !knownActionIds.Contains(id))
                    r.Add(i, $"Страница {i + 1}: действие {id} не найдено в библиотеке.");
            }
        }
        return r;
    }
}

public static class PanelSerializer
{
    public const int MaxBytes = 1024 * 1024;

    public static string ToJson(PanelDefinition p) => JsonSerializer.Serialize(p, NexoraJson.Options);

    public static PanelDefinition FromJson(string json)
    {
        if (json.Length > MaxBytes) throw new InvalidDataException("Файл панели слишком большой.");
        try
        {
            var p = JsonSerializer.Deserialize<PanelDefinition>(json, NexoraJson.Options)
                    ?? throw new InvalidDataException("Пустая конфигурация.");
            if (p.SchemaVersion != 1) throw new InvalidDataException("Неподдерживаемая версия конфигурации.");
            return p;
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException("Некорректный файл панели.", ex);
        }
    }
}
