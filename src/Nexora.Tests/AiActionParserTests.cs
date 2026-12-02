using Nexora.Core.Actions;
using Xunit;

namespace Nexora.Tests;

public class AiActionParserTests
{
    private const string Good = """
    {
      "name": "Игровой режим",
      "description": "Steam и музыка",
      "icon": "gamepad",
      "color": "#6020E0",
      "steps": [
        { "op": "OpenApp", "params": { "name": "Steam" }, "delayAfterMs": 3000 },
        { "op": "OpenUrl", "params": { "url": "https://music.youtube.com" } }
      ]
    }
    """;

    [Fact]
    public void GoodJson_ProducesValidDraft()
    {
        var r = AiActionParser.Parse(Good);
        Assert.NotNull(r.Draft);
        Assert.True(r.Validation.IsValid);
        Assert.True(r.Draft!.IsAiDraft);
        Assert.Equal(2, r.Draft.Steps.Count);
    }

    [Fact]
    public void FencedJson_IsAccepted()
    {
        var r = AiActionParser.Parse("```json\n" + Good + "\n```");
        Assert.True(r.Validation.IsValid);
    }

    [Fact]
    public void UnknownOperation_IsRejected()
    {
        var r = AiActionParser.Parse("""{"name":"x","steps":[{"op":"FormatDisk","params":{}}]}""");
        Assert.False(r.Validation.IsValid);
    }

    [Fact]
    public void PowerShell_IsForbiddenForAi()
    {
        var r = AiActionParser.Parse("""{"name":"x","steps":[{"op":"PowerShell","params":{"script":"Get-Process"}}]}""");
        Assert.False(r.Validation.IsValid);
        Assert.Empty(r.Draft!.Steps);
    }

    [Fact]
    public void NumericOpName_IsRejected()
    {
        var r = AiActionParser.Parse("""{"name":"x","steps":[{"op":"9","params":{}}]}""");
        Assert.False(r.Validation.IsValid);
    }

    [Fact]
    public void BrokenJson_ReturnsNoDraft()
    {
        var r = AiActionParser.Parse("это не json");
        Assert.Null(r.Draft);
        Assert.False(r.Validation.IsValid);
    }

    [Fact]
    public void Oversized_IsRejected()
    {
        var r = AiActionParser.Parse(new string('a', AiActionParser.MaxJsonLength + 1));
        Assert.Null(r.Draft);
    }

    [Fact]
    public void DangerousStep_FlagsConfirmation()
    {
        var r = AiActionParser.Parse("""{"name":"Выкл","steps":[{"op":"Shutdown","params":{}}]}""");
        Assert.True(r.Validation.IsValid);
        Assert.True(r.Validation.RequiresConfirmation);
    }
}
