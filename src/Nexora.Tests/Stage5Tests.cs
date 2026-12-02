using Nexora.Core.Actions;
using Xunit;

namespace Nexora.Tests;

public class Stage5Tests
{
    [Theory]
    [InlineData("Громкость на 40 процентов", OperationType.SetVolume, "level", "40")]
    [InlineData("сделай громкость 75", OperationType.SetVolume, "level", "75")]
    [InlineData("volume 30", OperationType.SetVolume, "level", "30")]
    [InlineData("Яркость 60%", OperationType.SetBrightness, "level", "60")]
    [InlineData("открой Discord", OperationType.OpenApp, "name", "discord")]
    [InlineData("запусти приложение Steam", OperationType.OpenApp, "name", "steam")]
    [InlineData("открой сайт youtube.com", OperationType.OpenUrl, "url", "https://youtube.com")]
    [InlineData("open site github.com", OperationType.OpenUrl, "url", "https://github.com")]
    public void Parse_WithParameters(string phrase, OperationType op, string key, string value)
    {
        var a = VoiceCommands.Parse(phrase);
        Assert.NotNull(a);
        Assert.Equal(op, a!.Steps[0].Operation);
        Assert.Equal(value, a.Steps[0].Parameters[key]);
    }

    [Theory]
    [InlineData("пауза", OperationType.MediaPlayPause)]
    [InlineData("включи музыку", OperationType.MediaPlayPause)]
    [InlineData("следующий трек", OperationType.MediaNext)]
    [InlineData("назад", OperationType.MediaPrevious)]
    [InlineData("выключи звук", OperationType.ToggleMute)]
    [InlineData("Сделай скриншот!", OperationType.Screenshot)]
    [InlineData("заблокируй компьютер", OperationType.LockPc)]
    [InlineData("отмени выключение", OperationType.CancelShutdown)]
    [InlineData("открой диспетчер задач", OperationType.OpenTaskManager)]
    [InlineData("open explorer", OperationType.OpenExplorer)]
    public void Parse_Simple(string phrase, OperationType op)
    {
        var a = VoiceCommands.Parse(phrase);
        Assert.NotNull(a);
        Assert.Equal(op, a!.Steps[0].Operation);
        Assert.True(ActionValidator.Validate(a).IsValid);
    }

    [Theory]
    [InlineData("выключи компьютер")]
    [InlineData("перезагрузи пк")]
    [InlineData("shutdown")]
    [InlineData("закрой браузер")]
    [InlineData("открой C:\\Windows\\cmd.exe")]
    [InlineData("открой cmd & del *")]
    [InlineData("громкость")]
    [InlineData("")]
    [InlineData("расскажи анекдот")]
    public void Parse_RejectsDangerousOrUnknown(string phrase) => Assert.Null(VoiceCommands.Parse(phrase));

    [Fact]
    public void Volume_IsClampedTo100() =>
        Assert.Equal("100", VoiceCommands.Parse("громкость 250")!.Steps[0].Parameters["level"]);

    [Theory]
    [InlineData("Нексора, открой настройки", "открой настройки")]
    [InlineData("nexora pause", "pause")]
    [InlineData("эй нексора создай кнопку для работы", "создай кнопку для работы")]
    [InlineData("нексора", "")]
    public void WakeWord_IsStripped(string phrase, string rest) => Assert.Equal(rest, VoiceCommands.StripWakeWord(phrase));

    [Theory]
    [InlineData("привет мир")]
    [InlineData("открой настройки")]
    public void WakeWord_Missing_ReturnsNull(string phrase) => Assert.Null(VoiceCommands.StripWakeWord(phrase));

    [Theory]
    [InlineData("открой настройки", "Settings")]
    [InlineData("перейди в магазин", "Store")]
    [InlineData("покажи журнал", "Journal")]
    [InlineData("открой раздел панели", "Panels")]
    [InlineData("go to devices", "Devices")]
    public void Navigation_Targets(string phrase, string section) => Assert.Equal(section, VoiceCommands.NavigationTarget(phrase));

    [Fact]
    public void Navigation_UnknownIsNull() => Assert.Null(VoiceCommands.NavigationTarget("открой блокнот"));

    [Theory]
    [InlineData("создай кнопку открыть steam")]
    [InlineData("create a button for work")]
    public void CreateRequest_Detected(string phrase) => Assert.True(VoiceCommands.IsCreateRequest(phrase));

    [Fact]
    public void NewOperations_AreValidated()
    {
        ActionDefinition One(OperationType op, params (string, string)[] p)
        {
            var s = new ActionStep { Operation = op };
            foreach (var (k, v) in p) s.Parameters[k] = v;
            return new ActionDefinition { Name = "t", Steps = { s } };
        }
        Assert.True(ActionValidator.Validate(One(OperationType.CancelShutdown)).IsValid);
        Assert.True(ActionValidator.Validate(One(OperationType.SetBrightness, ("level", "50"))).IsValid);
        Assert.False(ActionValidator.Validate(One(OperationType.SetBrightness, ("level", "150"))).IsValid);
        Assert.True(ActionValidator.Validate(One(OperationType.LaunchEpicGame, ("appName", "Fortnite"))).IsValid);
        Assert.False(ActionValidator.Validate(One(OperationType.LaunchEpicGame, ("appName", "a b;c"))).IsValid);
    }
}
