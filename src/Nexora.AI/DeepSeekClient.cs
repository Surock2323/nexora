using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Nexora.Core.Actions;

namespace Nexora.AI;

public sealed record AiResult(bool Ok, AiParseResult? Parse, string? Error, string? RawContent);

/// <summary>
/// Клиент DeepSeek API (только он; OpenAI не используется). Возвращает ЧЕРНОВИК действия:
/// ничего не выполняется, проверка и сохранение — на стороне пользователя.
/// </summary>
public sealed class DeepSeekClient
{
    public const string DefaultBaseUrl = "https://api.deepseek.com";
    public const string DefaultModel = "deepseek-chat";

    private readonly HttpClient _http;
    private readonly Func<string?> _apiKey;
    private readonly string _baseUrl;
    private readonly string _model;

    public DeepSeekClient(HttpClient http, Func<string?> apiKeyProvider, string baseUrl = DefaultBaseUrl, string model = DefaultModel)
    {
        _http = http;
        _apiKey = apiKeyProvider;
        _baseUrl = baseUrl.TrimEnd('/');
        _model = model;
    }

    public async Task<AiResult> CreateActionDraftAsync(string userRequest, CancellationToken ct = default)
    {
        var key = _apiKey();
        if (string.IsNullOrWhiteSpace(key))
            return Fail("API-ключ DeepSeek не задан. Введите его в AI Studio.");
        if (string.IsNullOrWhiteSpace(userRequest))
            return Fail("Опишите, что должна делать кнопка.");
        if (userRequest.Length > 2000)
            return Fail("Запрос слишком длинный (максимум 2000 символов).");

        var body = new
        {
            model = _model,
            messages = new object[]
            {
                new { role = "system", content = AiPrompts.BuildSystem() },
                new { role = "user", content = userRequest.Trim() }
            },
            response_format = new { type = "json_object" },
            temperature = 0.2,
            max_tokens = 1500,
            stream = false
        };

        using var msg = new HttpRequestMessage(HttpMethod.Post, _baseUrl + "/chat/completions")
        {
            Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json")
        };
        msg.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key.Trim());

        string text;
        try
        {
            using var resp = await _http.SendAsync(msg, ct).ConfigureAwait(false);
            text = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode) return Fail(Describe(resp.StatusCode));
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            return Fail("DeepSeek не ответил вовремя. Попробуйте ещё раз.");
        }
        catch (HttpRequestException)
        {
            return Fail("Нет связи с DeepSeek. Проверьте интернет-соединение.");
        }

        string? content;
        try
        {
            using var doc = JsonDocument.Parse(text);
            content = doc.RootElement.GetProperty("choices")[0].GetProperty("message").GetProperty("content").GetString();
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or IndexOutOfRangeException)
        {
            return Fail("DeepSeek вернул ответ неожиданного формата.");
        }

        if (string.IsNullOrWhiteSpace(content))
            return Fail("DeepSeek вернул пустой ответ.");

        var parse = AiActionParser.Parse(content);
        if (parse.Draft == null)
            return new AiResult(false, parse, parse.Validation.Errors.FirstOrDefault()?.Message ?? "Не удалось разобрать ответ AI.", content);

        return new AiResult(true, parse, null, content);
    }

    private static AiResult Fail(string error) => new(false, null, error, null);

    private static string Describe(HttpStatusCode code) => (int)code switch
    {
        400 => "DeepSeek отклонил запрос (400).",
        401 => "Неверный API-ключ DeepSeek.",
        402 => "Недостаточно средств на счёте DeepSeek.",
        422 => "DeepSeek не принял параметры запроса (422).",
        429 => "Слишком много запросов к DeepSeek. Подождите и повторите.",
        >= 500 => "Сервис DeepSeek временно недоступен. Повторите позже.",
        _ => $"Ошибка DeepSeek: HTTP {(int)code}."
    };
}
