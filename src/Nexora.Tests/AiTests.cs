using System.Net;
using System.Text;
using System.Text.Json;
using Nexora.AI;
using Xunit;

namespace Nexora.Tests;

public class AiTests
{
    private sealed class FakeHandler : HttpMessageHandler
    {
        public Func<HttpRequestMessage, HttpResponseMessage> Respond { get; set; } = _ => new HttpResponseMessage(HttpStatusCode.OK);
        public HttpRequestMessage? Last { get; private set; }
        public string? LastBody { get; private set; }
        public int Calls { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Calls++;
            Last = request;
            LastBody = request.Content == null ? null : await request.Content.ReadAsStringAsync(ct);
            return Respond(request);
        }
    }

    private static HttpResponseMessage Ok(string content)
    {
        var json = JsonSerializer.Serialize(new { choices = new[] { new { message = new { role = "assistant", content } } } });
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
    }

    private const string GoodAction =
        """{"name":"Игра","description":"d","icon":"gamepad","color":"#6020E0","steps":[{"op":"OpenApp","params":{"name":"Steam"},"delayAfterMs":3000},{"op":"LaunchSteamGame","params":{"appId":"730"}}]}""";

    [Fact]
    public async Task Success_ReturnsDraft_AndSendsCorrectRequest()
    {
        var h = new FakeHandler { Respond = _ => Ok(GoodAction) };
        var client = new DeepSeekClient(new HttpClient(h), () => "sk-test");
        var r = await client.CreateActionDraftAsync("открой Steam и запусти CS2");

        Assert.True(r.Ok);
        Assert.NotNull(r.Parse!.Draft);
        Assert.True(r.Parse.Validation.IsValid);
        Assert.Equal(2, r.Parse.Draft!.Steps.Count);

        Assert.Equal("https://api.deepseek.com/chat/completions", h.Last!.RequestUri!.ToString());
        Assert.Equal("Bearer", h.Last.Headers.Authorization!.Scheme);
        Assert.Equal("sk-test", h.Last.Headers.Authorization.Parameter);
        Assert.Contains("\"json_object\"", h.LastBody);
        Assert.Contains("deepseek-chat", h.LastBody);
        Assert.Contains("CS2", h.LastBody);
    }

    [Fact]
    public async Task MissingKey_FailsWithoutNetwork()
    {
        var h = new FakeHandler();
        var client = new DeepSeekClient(new HttpClient(h), () => null);
        var r = await client.CreateActionDraftAsync("что-нибудь");
        Assert.False(r.Ok);
        Assert.Equal(0, h.Calls);
    }

    [Theory]
    [InlineData(401, "ключ")]
    [InlineData(402, "средств")]
    [InlineData(429, "много")]
    [InlineData(503, "недоступен")]
    public async Task HttpErrors_AreExplained(int status, string expectedWord)
    {
        var h = new FakeHandler { Respond = _ => new HttpResponseMessage((HttpStatusCode)status) };
        var r = await new DeepSeekClient(new HttpClient(h), () => "k").CreateActionDraftAsync("тест");
        Assert.False(r.Ok);
        Assert.Contains(expectedWord, r.Error);
    }

    [Fact]
    public async Task NetworkFailure_IsReported()
    {
        var h = new FakeHandler { Respond = _ => throw new HttpRequestException("boom") };
        var r = await new DeepSeekClient(new HttpClient(h), () => "k").CreateActionDraftAsync("тест");
        Assert.False(r.Ok);
        Assert.Contains("связи", r.Error);
    }

    [Fact]
    public async Task GarbageAnswer_IsNotAnAction()
    {
        var h = new FakeHandler { Respond = _ => Ok("извините, не могу") };
        var r = await new DeepSeekClient(new HttpClient(h), () => "k").CreateActionDraftAsync("тест");
        Assert.False(r.Ok);
    }

    [Fact]
    public async Task DangerousAnswer_IsDraftWithConfirmationFlag()
    {
        var h = new FakeHandler { Respond = _ => Ok("""{"name":"Выкл","steps":[{"op":"Shutdown","params":{}}]}""") };
        var r = await new DeepSeekClient(new HttpClient(h), () => "k").CreateActionDraftAsync("выключи пк");
        Assert.True(r.Ok);
        Assert.True(r.Parse!.Validation.RequiresConfirmation);
    }

    [Fact]
    public async Task PowerShellFromAi_IsRejected()
    {
        var h = new FakeHandler { Respond = _ => Ok("""{"name":"x","steps":[{"op":"PowerShell","params":{"script":"rm -r /"}}]}""") };
        var r = await new DeepSeekClient(new HttpClient(h), () => "k").CreateActionDraftAsync("тест");
        Assert.False(r.Parse!.Validation.IsValid);
    }

    [Fact]
    public async Task AiErrorField_IsSurfaced()
    {
        var h = new FakeHandler { Respond = _ => Ok("""{"name":"","steps":[],"error":"Это нельзя сделать"}""") };
        var r = await new DeepSeekClient(new HttpClient(h), () => "k").CreateActionDraftAsync("поменяй обои");
        Assert.False(r.Parse!.Validation.IsValid);
        Assert.Contains(r.Parse.Validation.Errors, e => e.Message.Contains("нельзя"));
    }

    [Fact]
    public void Prompt_ListsAllowedOps_AndHidesForbidden()
    {
        var p = AiPrompts.BuildSystem();
        Assert.Contains("- LaunchSteamGame(", p);
        Assert.Contains("- OpenUrl(", p);
        Assert.DoesNotContain("- PowerShell(", p);
        Assert.DoesNotContain("- RunScript(", p);
        Assert.DoesNotContain("- RunExe(", p);
    }
}
