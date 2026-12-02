using Nexora.Core.Update;
using Xunit;

namespace Nexora.Tests;

public class UpdateTests
{
    [Fact]
    public void Parse_ValidFile()
    {
        var i = UpdateChecker.Parse("""{"version":"0.2.1","url":"https://example.com/nexora","notes":"Исправления"}""");
        Assert.NotNull(i);
        Assert.Equal(new Version(0, 2, 1), i!.Version);
        Assert.Equal("https://example.com/nexora", i.Url);
        Assert.Equal("Исправления", i.Notes);
    }

    [Theory]
    [InlineData("""{"version":"0.2.1","url":"http://example.com/nexora"}""")]
    [InlineData("""{"version":"0.2.1","url":"file:///C:/x.exe"}""")]
    [InlineData("""{"version":"abc","url":"https://example.com"}""")]
    [InlineData("""{"url":"https://example.com"}""")]
    [InlineData("не json")]
    [InlineData("")]
    public void Parse_RejectsBadFiles(string json) => Assert.Null(UpdateChecker.Parse(json));

    [Fact]
    public void IsNewer_ComparesVersions()
    {
        var i = UpdateChecker.Parse("""{"version":"1.0.0","url":"https://example.com"}""")!;
        Assert.True(UpdateChecker.IsNewer(new Version(0, 9, 9), i));
        Assert.False(UpdateChecker.IsNewer(new Version(1, 0, 0), i));
        Assert.False(UpdateChecker.IsNewer(new Version(2, 0, 0), i));
    }
}
