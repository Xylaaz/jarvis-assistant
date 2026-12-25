using System.Net.Http.Headers;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;

namespace Jarvis.Core;

public interface IAi
{
    /// <summary>Short label such as "llama3.2 · on this PC", or null when no provider is ready.</summary>
    string? Describe();
    /// <summary>Why no answer is possible right now, or null.</summary>
    string? Problem();
    IAsyncEnumerable<string> StreamAsync(IReadOnlyList<(string Role, string Text)> messages, CancellationToken ct);
}

/// <summary>Any server with an OpenAI-style /chat/completions endpoint: Ollama or LM Studio locally, or a hosted service.</summary>
public sealed class ChatCompletions(HttpClient http, Func<Settings> settings, Func<string?> apiKey) : IAi
{
    public static bool IsLocal(string url) => Uri.TryCreate(url, UriKind.Absolute, out var u) && u.IsLoopback;
    public static string? Problem(Settings s) =>
        s.AiProvider == "off" ? "No AI provider is set up." :
        s.AiModel.Length == 0 ? "Choose an AI model in Settings." :
        !Uri.TryCreate(s.AiUrl, UriKind.Absolute, out var u) || u.Scheme is not ("http" or "https") ? "The AI address is not valid." :
        !u.IsLoopback && u.Scheme != "https" ? "Remote AI addresses must use https." :
        !u.IsLoopback && !s.AllowRemote ? "Sending questions off this PC is switched off." : null;
    string? IAi.Problem() => Problem(settings());
    public string? Describe()
    {
        var s = settings();
        return Problem(s) != null ? null : s.AiModel + (IsLocal(s.AiUrl) ? " · on this PC" : " · " + new Uri(s.AiUrl).Host);
    }
    public IAsyncEnumerable<string> StreamAsync(IReadOnlyList<(string Role, string Text)> messages, CancellationToken ct)
    {
        var s = settings();
        if (Problem(s) is { } p) throw new InvalidOperationException(p);
        return Stream(http, s.AiUrl, apiKey(), s.AiModel, messages, !IsLocal(s.AiUrl), ct);
    }
    /// <param name="model">Null for the built-in AI, which also switches off slow step-by-step reasoning.</param>
    public static async IAsyncEnumerable<string> Stream(HttpClient http, string url, string? key, string? model, IReadOnlyList<(string Role, string Text)> messages, bool redact, [EnumeratorCancellation] CancellationToken ct)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, url.TrimEnd('/') + "/chat/completions");
        var msgs = messages.Select(m => new { role = m.Role, content = redact ? Redactor.Clean(m.Text) : m.Text });
        object body = model is null ? new { stream = true, messages = msgs, max_tokens = 500, temperature = 0.4, cache_prompt = true, chat_template_kwargs = new { enable_thinking = false } } : new { model, stream = true, messages = msgs };
        req.Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
        if (key is { Length: > 0 }) req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
        using var res = await http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        if (!res.IsSuccessStatusCode) throw new HttpRequestException($"The AI service answered with error {(int)res.StatusCode}.");
        using var reader = new StreamReader(await res.Content.ReadAsStreamAsync(ct).ConfigureAwait(false));
        while (await reader.ReadLineAsync(ct).ConfigureAwait(false) is { } line)
        {
            if (!line.StartsWith("data:")) continue;
            var data = line[5..].Trim();
            if (data == "[DONE]") yield break;
            using var doc = JsonDocument.Parse(data);
            if (doc.RootElement.TryGetProperty("choices", out var ch) && ch.GetArrayLength() > 0 && ch[0].TryGetProperty("delta", out var d) &&
                d.TryGetProperty("content", out var c) && c.ValueKind == JsonValueKind.String && c.GetString() is { Length: > 0 } text) yield return text;
        }
    }
}
