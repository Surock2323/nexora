using Nexora.Core.Actions;
using Nexora.Core.Store;
using Xunit;

namespace Nexora.Tests;

public class Stage3Tests
{
    [Fact]
    public void SteamGame_AppIdRange()
    {
        ActionDefinition Make(string id)
        {
            var a = new ActionDefinition { Name = "CS2" };
            var s = new ActionStep { Operation = OperationType.LaunchSteamGame };
            s.Parameters["appId"] = id;
            a.Steps.Add(s);
            return a;
        }
        Assert.True(ActionValidator.Validate(Make("730")).IsValid);
        Assert.False(ActionValidator.Validate(Make("0")).IsValid);
        Assert.False(ActionValidator.Validate(Make("abc")).IsValid);
    }

    [Fact]
    public void Ai_CannotUseRunExe_OrArgs_OrPathsAsAppName()
    {
        Assert.False(AiActionParser.Parse("""{"name":"x","steps":[{"op":"RunExe","params":{"path":"C:\\a.exe"}}]}""").Validation.IsValid);
        Assert.False(AiActionParser.Parse("""{"name":"x","steps":[{"op":"OpenApp","params":{"name":"cmd","args":"/c del *"}}]}""").Validation.IsValid);
        Assert.False(AiActionParser.Parse("""{"name":"x","steps":[{"op":"OpenApp","params":{"name":"C:\\Windows\\cmd.exe"}}]}""").Validation.IsValid);
        Assert.True(AiActionParser.Parse("""{"name":"x","steps":[{"op":"OpenApp","params":{"name":"Discord"}}]}""").Validation.IsValid);
    }

    [Fact]
    public void KeyHelpers_Work()
    {
        Assert.True(ActionValidator.IsKey("F5"));
        Assert.False(ActionValidator.IsKey("F13"));
        Assert.True(ActionValidator.IsKeyCombo("Alt+Tab"));
        Assert.False(ActionValidator.IsKeyCombo("Ctrl+Alt"));
    }

    [Fact]
    public void Winget_Table_IsParsed()
    {
        var text =
            "Name               Id                      Version   Source\r\n" +
            "---------------------------------------------------------------\r\n" +
            "Discord            Discord.Discord         1.0.9100  winget\r\n" +
            "Steam              Valve.Steam             2.10.91   winget\r\n";
        var list = WingetOutputParser.Parse(text);
        Assert.Equal(2, list.Count);
        Assert.Equal("Discord.Discord", list[0].Id);
        Assert.Equal("Steam", list[1].Name);
        Assert.Equal("winget", list[1].Source);
    }

    [Fact]
    public void Winget_Upgrade_HasAvailableColumn()
    {
        var text =
            "Name   Id            Version  Available  Source\n" +
            "---------------------------------------------\n" +
            "Java   Oracle.JDK.21  21.0.1   21.0.4     winget\n" +
            "\n1 upgrades available.\n";
        var list = WingetOutputParser.Parse(text);
        Assert.Single(list);
        Assert.Equal("21.0.4", list[0].Available);
    }

    [Fact]
    public void Winget_NoTable_ReturnsEmpty() => Assert.Empty(WingetOutputParser.Parse("No package found."));
}
