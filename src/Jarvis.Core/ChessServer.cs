using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Jarvis.Core;

/// <summary>Serves the chess board to a browser on this PC only. A secret path keeps other web pages out.</summary>
public sealed class ChessServer(ChessGame game) : IDisposable
{
    HttpListener? _l; string _base = ""; readonly object _gate = new(); long _seen;
    /// <summary>True while a board is open in a browser.</summary>
    public bool Watched => Environment.TickCount64 - Interlocked.Read(ref _seen) < 3000;
    public string Start()
    {
        lock (_gate)
        {
            if (_l != null) return _base;
            for (int i = 0; ; i++)
            {
                int port = Random.Shared.Next(41000, 48000); var l = new HttpListener(); var url = $"http://localhost:{port}/{Convert.ToHexString(RandomNumberGenerator.GetBytes(12)).ToLowerInvariant()}/"; l.Prefixes.Add(url);
                try { l.Start(); _l = l; _base = url; _ = Loop(l); return url; } catch (HttpListenerException) when (i < 20) { l.Close(); }
            }
        }
    }
    async Task Loop(HttpListener l) { while (l.IsListening) try { var c = await l.GetContextAsync().ConfigureAwait(false); _ = Task.Run(() => Handle(c)); } catch (Exception e) when (e is HttpListenerException or ObjectDisposedException or InvalidOperationException) { return; } }
    void Handle(HttpListenerContext c)
    {
        try
        {
            var path = c.Request.Url!.AbsolutePath[(new Uri(_base).AbsolutePath.Length)..]; object? reply = null; var origin = c.Request.Headers["Origin"];
            if (origin != null && origin != new Uri(_base).GetLeftPart(UriPartial.Authority)) { c.Response.StatusCode = 403; c.Response.Close(); return; }
            c.Response.Headers["Cache-Control"] = "no-store"; c.Response.Headers["X-Frame-Options"] = "DENY";
            if (path == "" && c.Request.HttpMethod == "GET") { using var s = typeof(ChessServer).Assembly.GetManifestResourceStream("chess.html")!; c.Response.ContentType = "text/html; charset=utf-8"; s.CopyTo(c.Response.OutputStream); c.Response.Close(); return; }
            if (path == "state") { Interlocked.Exchange(ref _seen, Environment.TickCount64); reply = game.State(); }
            else if (c.Request.HttpMethod == "POST" && c.Request.ContentLength64 is >= 0 and < 1000)
            {
                using var d = JsonDocument.Parse(c.Request.InputStream); var r = d.RootElement;
                reply = path switch
                {
                    "move" => new { error = Move(r.GetProperty("uci").GetString() ?? "") },
                    "new" => New(r.GetProperty("white").GetBoolean(), r.GetProperty("level").GetString() ?? ""),
                    "undo" => new { text = game.Undo() }, "resign" => new { text = game.Resign() }, _ => null
                };
            }
            if (reply is null) c.Response.StatusCode = 404; else { c.Response.ContentType = "application/json"; c.Response.OutputStream.Write(JsonSerializer.SerializeToUtf8Bytes(reply)); }
            c.Response.Close();
        }
        catch (Exception e) when (e is HttpListenerException or ObjectDisposedException or JsonException or KeyNotFoundException or InvalidOperationException) { try { c.Response.StatusCode = 400; c.Response.Close(); } catch (Exception) { } }
    }
    object New(bool white, string level) { game.New(white, Enum.TryParse<ChessLevel>(level, out var l) ? l : ChessLevel.Medium); return new { ok = true }; }
    string? Move(string uci) { var m = game.Board.Legal().Where(x => x.Uci == uci).ToList(); return m.Count == 1 ? game.Play(m[0]) : "That move isn’t legal."; }
    public void Dispose() { lock (_gate) { _l?.Close(); _l = null; } }
}
