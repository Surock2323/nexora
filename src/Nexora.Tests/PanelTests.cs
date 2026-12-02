using Nexora.Core.Panels;
using Xunit;

namespace Nexora.Tests;

public class PanelTests
{
    [Theory]
    [InlineData(GridLayout.Grid2x2, 4)]
    [InlineData(GridLayout.Grid3x2, 6)]
    [InlineData(GridLayout.Grid4x2, 8)]
    public void Capacity_MatchesSpec(GridLayout l, int expected) =>
        Assert.Equal(expected, GridLayoutInfo.Capacity(l));

    [Fact]
    public void CellOutsideGrid_Fails()
    {
        var p = new PanelDefinition { Name = "P", Layout = GridLayout.Grid2x2 };
        p.Pages[0].Cells.Add(new PanelCell { Index = 4 });
        Assert.False(PanelValidator.Validate(p, new HashSet<Guid>()).IsValid);
    }

    [Fact]
    public void UnknownAction_Fails()
    {
        var p = new PanelDefinition { Name = "P" };
        p.Pages[0].Cells.Add(new PanelCell { Index = 0, ActionId = Guid.NewGuid() });
        Assert.False(PanelValidator.Validate(p, new HashSet<Guid>()).IsValid);
    }

    [Fact]
    public void ExportImport_RoundTrips_AndCopyGetsNewId()
    {
        var id = Guid.NewGuid();
        var p = new PanelDefinition { Name = "Работа", Layout = GridLayout.Grid4x2 };
        p.Pages[0].Cells.Add(new PanelCell { Index = 7, ActionId = id });

        var back = PanelSerializer.FromJson(PanelSerializer.ToJson(p));
        Assert.Equal(p.Id, back.Id);
        Assert.Equal(GridLayout.Grid4x2, back.Layout);
        Assert.Equal(id, back.Pages[0].Cells[0].ActionId);
        Assert.True(PanelValidator.Validate(back, new HashSet<Guid> { id }).IsValid);

        var copy = p.Copy("Копия");
        Assert.NotEqual(p.Id, copy.Id);
        Assert.Equal("Копия", copy.Name);
    }

    [Fact]
    public void GarbageImport_Throws() =>
        Assert.Throws<InvalidDataException>(() => PanelSerializer.FromJson("{ not json"));
}
