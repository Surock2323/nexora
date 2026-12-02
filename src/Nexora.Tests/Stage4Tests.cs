using Nexora.Core.Actions;
using Nexora.Core.Panels;
using Xunit;

namespace Nexora.Tests;

public class Stage4Tests
{
    [Theory]
    [InlineData(ModeTemplate.Presentation)]
    [InlineData(ModeTemplate.Games)]
    [InlineData(ModeTemplate.Work)]
    [InlineData(ModeTemplate.Media)]
    public void Template_ActionsAndPanel_AreValid(ModeTemplate t)
    {
        var (actions, panel) = PanelTemplates.Create(t);
        Assert.NotEmpty(actions);
        foreach (var a in actions)
        {
            var r = ActionValidator.Validate(a);
            Assert.True(r.IsValid, a.Name + ": " + string.Join("; ", r.Errors.Select(e => e.Message)));
            Assert.False(r.RequiresConfirmation, a.Name);
        }
        Assert.True(actions.Count <= GridLayoutInfo.Capacity(panel.Layout));
        var ids = actions.Select(a => a.Id).ToHashSet();
        Assert.True(PanelValidator.Validate(panel, ids).IsValid);
    }

    [Fact]
    public void Templates_HaveDistinctNames()
    {
        var names = Enum.GetValues<ModeTemplate>().Select(t => PanelTemplates.Create(t).Panel.Name).ToList();
        Assert.Equal(names.Count, names.Distinct().Count());
    }
}
