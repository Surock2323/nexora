using Nexora.Core.Actions;
using Xunit;

namespace Nexora.Tests;

public class ActionValidatorTests
{
    private static ActionDefinition Make(params ActionStep[] steps) => new()
    {
        Name = "Test", Icon = "bolt", ColorHex = "#112233", Steps = steps.ToList()
    };

    private static ActionStep Step(OperationType op, params (string k, string v)[] ps)
    {
        var s = new ActionStep { Operation = op };
        foreach (var (k, v) in ps) s.Parameters[k] = v;
        return s;
    }

    [Fact]
    public void ValidAction_Passes()
    {
        var a = Make(Step(OperationType.OpenUrl, ("url", "https://music.youtube.com")),
                     Step(OperationType.SetVolume, ("level", "40")));
        var r = ActionValidator.Validate(a);
        Assert.True(r.IsValid);
        Assert.False(r.RequiresConfirmation);
    }

    [Fact]
    public void EmptySteps_Fails() => Assert.False(ActionValidator.Validate(Make()).IsValid);

    [Theory]
    [InlineData("javascript:alert(1)")]
    [InlineData("file:///C:/Windows/system32/cmd.exe")]
    [InlineData("not a url")]
    public void BadUrl_Fails(string url)
    {
        var r = ActionValidator.Validate(Make(Step(OperationType.OpenUrl, ("url", url))));
        Assert.False(r.IsValid);
    }

    [Fact]
    public void Shutdown_IsCritical_AndRequiresConfirmation()
    {
        var r = ActionValidator.Validate(Make(Step(OperationType.Shutdown)));
        Assert.True(r.IsValid);
        Assert.Equal(DangerLevel.Critical, r.MaxDanger);
        Assert.True(r.RequiresConfirmation);
    }

    [Theory]
    [InlineData("-1")]
    [InlineData("101")]
    [InlineData("abc")]
    public void Volume_OutOfRange_Fails(string level)
    {
        var r = ActionValidator.Validate(Make(Step(OperationType.SetVolume, ("level", level))));
        Assert.False(r.IsValid);
    }

    [Fact]
    public void RelativeExePath_Fails()
    {
        var r = ActionValidator.Validate(Make(Step(OperationType.RunExe, ("path", "steam.exe"))));
        Assert.False(r.IsValid);
    }

    [Fact]
    public void FullExePath_Passes()
    {
        var r = ActionValidator.Validate(Make(Step(OperationType.RunExe, ("path", @"C:\Program Files\Steam\steam.exe"))));
        Assert.True(r.IsValid);
    }

    [Fact]
    public void PathTraversal_Fails()
    {
        var r = ActionValidator.Validate(Make(Step(OperationType.RunExe, ("path", @"C:\Games\..\Windows\evil.exe"))));
        Assert.False(r.IsValid);
    }

    [Fact]
    public void UnknownParameter_Fails()
    {
        var r = ActionValidator.Validate(Make(Step(OperationType.LockPc, ("foo", "bar"))));
        Assert.False(r.IsValid);
    }

    [Fact]
    public void KeyCombo_Works()
    {
        Assert.True(ActionValidator.Validate(Make(Step(OperationType.KeyCombo, ("keys", "Ctrl+Shift+Esc")))).IsValid);
        Assert.False(ActionValidator.Validate(Make(Step(OperationType.KeyCombo, ("keys", "Ctrl+Shift")))).IsValid);
        Assert.False(ActionValidator.Validate(Make(Step(OperationType.KeyCombo, ("keys", "Ctrl+Banana")))).IsValid);
    }

    [Fact]
    public void NegativeDelay_Fails()
    {
        var s = Step(OperationType.LockPc);
        s.DelayAfterMs = -5;
        Assert.False(ActionValidator.Validate(Make(s)).IsValid);
    }
}
