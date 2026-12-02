namespace Nexora.Core.Actions;

public sealed class ActionStep
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public OperationType Operation { get; set; }
    public Dictionary<string, string> Parameters { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public int DelayAfterMs { get; set; }
}

public sealed class ActionDefinition
{
    public int SchemaVersion { get; set; } = 1;
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public string Icon { get; set; } = "bolt";
    public string ColorHex { get; set; } = "#6020E0";
    public List<ActionStep> Steps { get; set; } = new();
    /// <summary>Черновик от AI: нельзя запускать, пока пользователь не проверил и не сохранил.</summary>
    public bool IsAiDraft { get; set; }
}
