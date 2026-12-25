// Self-contained test runner: no packages to restore. Exit code is the number of failures.
using System.Diagnostics;
using System.Net;
using System.Runtime.CompilerServices;
using System.Text;
using Jarvis.Core;

if (args is ["orb", var file, ..]) { var o = new OrbRenderer(860, 860); var sw = Stopwatch.StartNew(); byte[] px = []; for (int i = 0; i < 30; i++) px = o.Render(4 + i / 30.0, 0.15f, 1); Console.WriteLine($"{sw.ElapsedMilliseconds / 30.0:0.0} ms/frame at {o.Size}px"); File.WriteAllBytes(file, px); return 0; }

if (args is ["serve"]) { var g = new ChessGame(); g.Said += Console.WriteLine; using var s = new ChessServer(g); Console.WriteLine(s.Start()); g.New(true, ChessLevel.Medium); await Task.Delay(60000); return 0; }
if (args is ["meta", var mf]) { File.WriteAllBytes(mf, NaturalVoices.ModelMetadata()); return 0; }
if (args is ["docs", var dir]) { new Settings().Save(Path.Combine(dir, "docs/settings.example.json")); File.WriteAllText(Path.Combine(dir, "voices/manifest.json"), CueLibrary.Manifest()); return 0; }

int pass = 0, fail = 0;
async Task Test(string name, Func<Task> body)
{
    try { await body().WaitAsync(TimeSpan.FromSeconds(20)); pass++; Console.WriteLine("PASS  " + name); }
    catch (Exception e) { fail++; Console.WriteLine($"FAIL  {name}\n      {e.Message}"); }
}
Task T(string name, Action body) => Test(name, () => { body(); return Task.CompletedTask; });
void Eq<X>(X want, X got, [CallerArgumentExpression(nameof(got))] string? e = null) { if (!EqualityComparer<X>.Default.Equals(want, got)) throw new Exception($"{e}: expected <{want}>, got <{got}>"); }
void Ok(bool c, [CallerArgumentExpression(nameof(c))] string? e = null) { if (!c) throw new Exception("not true: " + e); }

var noon = new DateTimeOffset(new DateTime(2026, 3, 4, 12, 0, 0, DateTimeKind.Local));
Intent P(string s) => Router.Parse(s, noon);
TimeSpan Min(double m) => TimeSpan.FromMinutes(m);

await T("routing: timers in many phrasings", () =>
{
    foreach (var (s, m, l) in new (string, double, string)[] {
        ("Jarvis, set a timer for ten minutes", 10, ""), ("J.A.R.V.I.S. set a timer for 10 minutes.", 10, ""), ("Hey Jarvis, timer for 90 seconds please", 1.5, ""), ("Timer for 5 seconds", 5 / 60.0, ""),
        ("set a ten-minute timer", 10, ""), ("start a timer for an hour and a half", 90, ""), ("set a timer for half an hour", 30, ""), ("set a timer for one hour and twenty five minutes", 85, ""),
        ("Set a pasta timer for 9 minutes", 9, "pasta"), ("timer 5 minutes called tea", 5, "tea"), ("set a timer for 12 minutes for the eggs", 12, "eggs"), ("1h 30m timer", 90, ""), ("can you set a timer for two and a half minutes", 2.5, ""),
        ("set a timer for a hundred and twenty seconds", 2, ""), ("set another timer for 3 minutes", 3, "") })
    { var i = P(s); if (i is not SetTimer t) throw new Exception($"{s} → {i}"); if (Math.Abs((t.Length - Min(m)).TotalSeconds) > .5 || t.Label != l) throw new Exception($"{s} → {t}"); }
});
await T("routing: cancel, status and vague timers", () =>
{
    Eq<Intent>(new CancelTimers(null, false, true), P("Cancel that timer.")); Eq<Intent>(new CancelTimers("pasta", false, false), P("cancel the pasta timer"));
    Eq<Intent>(new CancelTimers(null, true, false), P("cancel all timers")); Eq<Intent>(new CancelTimers(null, false, false), P("stop the timer"));
    Ok(P("how long is left on my timer?") is TimerStatus); Ok(P("set a timer") is NeedsDetail); Ok(P("set a timer for 0 seconds") is NeedsDetail); Ok(P("timer for 9999 days") is NeedsDetail);
});
await T("routing: reminders", () =>
{
    Eq<Intent>(new SetReminder(noon + Min(20), "call mum"), P("remind me to call mum in 20 minutes")); Eq<Intent>(new SetReminder(noon + Min(20), "call mum"), P("remind me in twenty minutes to call mum"));
    Eq<Intent>(new SetReminder(noon + Min(300), "stretch"), P("remind me to stretch at 5pm")); Eq<Intent>(new SetReminder(noon + Min(300), "stretch"), P("remind me at 5 to stretch"));
    Eq<Intent>(new SetReminder(noon.AddHours(21), "post the PR"), P("remind me to post the PR tomorrow at 9 am")); Eq<Intent>(new SetReminder(noon + Min(330), "leave"), P("Remind me at 17:30 to leave."));
    Ok(P("remind me to breathe") is NeedsDetail);
});
await T("routing: PC control", () =>
{
    Eq<Intent>(new OpenTarget("Chrome"), P("open Chrome")); Eq<Intent>(new OpenTarget("Visual Studio Code"), P("Jarvis, please launch Visual Studio Code app")); Eq<Intent>(new CloseApp("notepad"), P("close notepad"));
    Eq<Intent>(new Volume(VolumeOp.Set, 40), P("set the volume to forty percent")); Eq<Intent>(new Volume(VolumeOp.Change, -10), P("turn the volume down")); Eq<Intent>(new Volume(VolumeOp.Change, 20), P("turn it up by 20 volume")); Eq<Intent>(new Volume(VolumeOp.Mute), P("mute")); Eq<Intent>(new Volume(VolumeOp.Unmute), P("unmute my pc".Replace("my ", "")));
    Eq<Intent>(new Power(PowerOp.Shutdown), P("shut down my pc")); Eq<Intent>(new Power(PowerOp.Lock), P("lock the computer")); Eq<Intent>(new Stats("cpu"), P("what's my cpu usage")); Eq<Intent>(new Stats("all"), P("how is my PC doing?")); Eq<Intent>(new Stats("ram"), P("how much RAM is free"));
    Ok(P("Open my plugins folder") is OpenPlugins); Eq<Intent>(new FindFiles("invoice"), P("find files named invoice")); Eq<Intent>(new WebSearch("wpf tutorials"), P("search the web for wpf tutorials")); Eq<Intent>(new Media(MediaOp.Next), P("next song"));
    Eq<Intent>(new MoveFile(@"C:\a b.txt", "Documents"), P("move \"C:\\a b.txt\" to Documents")); Ok(P("shut down the argument that timers are bad for kids") is not Power);
});
await T("routing: notes, memory, small talk, open questions", () =>
{
    Eq<Intent>(new AddNote("buy cables"), P("Note: buy cables")); Eq<Intent>(new AddNote("set a timer later"), P("take a note that set a timer later")); Ok(P("show my notes") is ShowSaved { Memory: false }); Eq<Intent>(new Remember("I prefer tea"), P("remember that I prefer tea"));
    Ok(P("what time is it?") is TellTime); Ok(P("what's the time") is TellTime); Ok(P("what's the date") is TellDate); Ok(P("Hey Jarvis") is Greeting); Ok(P("stop") is Stop); Ok(P("never mind") is No);
    Ok(P("play chess") is StartChess); Ok(P("open chess in chrome") is StartChess); Eq<Intent>(new StartChess(false, ChessLevel.Hard, false), P("let's play chess, I'm black, hard")); Ok(P("how do I get better at chess") is Chat);
    foreach (var q in new[] { "why is the sky blue?", "what is a timer interrupt in embedded C", "how do noise cancelling headphones work", "write a haiku about time" }) if (P(q) is not Chat) throw new Exception(q + " → " + P(q));
});

await T("chess: rules match the published move counts", () =>
{
    Eq(197281L, new ChessBoard().Perft(4)); Eq(97862L, new ChessBoard("r3k2r/p1ppqpb1/bn2pnp1/3PN3/1p2P3/2N2Q1p/PPPBBPPP/R3K2R w KQkq - 0 1").Perft(3)); Eq(43238L, new ChessBoard("8/2p5/3p4/KP5r/1R3p1k/8/4P1P1/8 w - - 0 1").Perft(4));
    Eq(9467L, new ChessBoard("r3k2r/Pppp1ppp/1b3nbN/nP6/BBP1P3/q4N2/Pp1P2PP/R2Q1RK1 w kq - 0 1").Perft(3)); Eq(62379L, new ChessBoard("rnbq1k1r/pp1Pbppp/2p5/8/2B5/8/PPP1NnPP/RNBQK2R w KQ - 1 8").Perft(3));
});
await T("chess: spoken and typed moves", () =>
{
    var b = new ChessBoard(); foreach (var (s, u) in new[] { ("e4", "e2e4"), ("E4.", "e2e4"), ("pawn to e4", "e2e4"), ("knight to f3", "g1f3"), ("Night to F three", "g1f3"), ("Nf3", "g1f3"), ("e2 to e4", "e2e4"), ("move my knight to c3 please", "b1c3"), ("play d4", "d2d4") }) { var m = b.Match(s); if (m is not { Count: 1 } || m[0].Uci != u) throw new Exception($"{s} → {(m is null ? "null" : string.Join(",", m.Select(x => x.Uci)))}"); }
    Ok(b.Match("tell me about e4 openings") is null); Ok(b.Match("what time is it") is null); Eq(0, b.Match("queen to h5")!.Count);
    var c = new ChessBoard("r3k2r/8/8/8/8/8/8/R3K2R w KQkq - 0 1"); Eq("e1g1", c.Match("castle kingside")![0].Uci); Eq("e1c1", c.Match("castle queen side")![0].Uci); Eq("I castle kingside.", c.Speak(c.Match("O-O")![0]).Replace(", check", ""));
    var p = new ChessBoard("8/P6k/8/8/8/8/8/K7 w - - 0 1"); Eq('Q', p.Match("a8")![0].Promo); Eq('N', p.Match("a8 promote to knight")![0].Promo); Eq("a8=Q", p.San(p.Match("a8")![0]));
});
await T("chess: engine finds mates and wins material", () =>
{
    var e = new ChessEngine(); Move B(string f) => e.Best(new ChessBoard(f), 1500, 6, 0, [], new Random(1)); Eq("a1a8", B("6k1/5ppp/8/8/8/8/5PPP/R5K1 w - - 0 1").Uci); Eq("d1d5", B("k7/8/8/3q4/8/8/8/K2R4 w - - 0 1").Uci);
    var two = new ChessBoard("7k/8/8/8/8/8/R7/1R4K1 w - - 0 1"); for (int i = 0; i < 9 && two.Legal().Count > 0; i++) two = two.After(e.Best(two, 700, 6, 0, [], new Random(1))); Ok(two.Legal().Count == 0 && two.InCheck(two.White));
});
await Test("chess: a full game by voice commands, on every level", async () =>
{
    foreach (var lv in Enum.GetValues<ChessLevel>())
    {
        using var x = new Rig(noon); await x.A.Submit($"let's play chess, {lv}"); Ok(x.Pc.Log[0].StartsWith("chrome http://localhost:")); Eq(lv, x.A.Chess.Level); await x.A.Submit("e4"); for (int i = 0; i < 400 && (x.A.Chess.Thinking || !x.A.Chess.Board.White); i++) await Task.Delay(10); Ok(x.A.Chess.Board.White); Eq(2, x.A.Chess.Board.Full);
        await x.A.Submit("king to e5"); Ok(x.Last.Contains("isn’t legal")); await x.A.Submit("take that back"); Eq(ChessBoard.Start, x.A.Chess.Board.Fen); await x.A.Submit("what time is it"); Ok(x.Last.StartsWith("It’s")); await x.A.Submit("I resign"); Ok(x.Last.Contains("resigned"));
    }
});
await Test("chess: board page works over HTTP and rejects other sites", async () =>
{
    var g = new ChessGame(); using var s = new ChessServer(g); var u = s.Start(); using var h = new HttpClient(); Ok((await h.GetStringAsync(u)).Contains("Chess with JARVIS")); HttpContent J(string j) => new StringContent(j, Encoding.UTF8, "application/json");
    await h.PostAsync(u + "new", J("{\"white\":true,\"level\":\"Easy\"}")); Ok((await (await h.PostAsync(u + "move", J("{\"uci\":\"e2e5\"}"))).Content.ReadAsStringAsync()).Contains("legal")); await h.PostAsync(u + "move", J("{\"uci\":\"e2e4\"}")); await Task.Delay(700); Ok((await h.GetStringAsync(u + "state")).Contains("\"userWhite\":true")); Eq(2, g.Board.Full);
    var evil = new HttpRequestMessage(HttpMethod.Post, u + "resign") { Content = J("{}") }; evil.Headers.Add("Origin", "https://evil.example"); Eq(HttpStatusCode.Forbidden, (await h.SendAsync(evil)).StatusCode); Eq("", g.Result); Eq(HttpStatusCode.NotFound, (await h.GetAsync(new Uri(new Uri(u), "/wrong/state"))).StatusCode);
});
await Test("no approvals: actions run at once, shutdown can still be cancelled", async () =>
{
    using var x = new Rig(noon); x.Settings.AskFirst = false; await x.A.Submit("open Chrome"); await Task.Delay(60); Eq("launch Chrome", x.Pc.Log[0]); var (a, b, f) = x.Files(); await x.A.Submit($"move \"{f}\" to \"{b}\""); await Task.Delay(100); Ok(!File.Exists(f)); Ok(x.Gate.Pending is null);
    await x.A.Submit("shut down my pc"); Ok(x.Last.Contains("10 seconds")); await x.A.Submit("cancel"); Ok(x.Last.Contains("stays on")); Ok(!x.Pc.Log.Contains("power"));
});
await T("math: instant answers in many phrasings", () =>
{
    foreach (var (q, a) in new[] { ("1 + 1 is equal.", "1 + 1 is 2."), ("1+1", "1 + 1 is 2."), ("It was two plus two.", "2 + 2 is 4."), ("Yo what's do plus dude?", "2 + 2 is 4."), ("yo what's two plus two dude", "2 + 2 is 4."), ("what's for times ate", "4 × 8 is 32."), ("Jarvis, five plus tree please", "5 + 3 is 8."), ("what's 12 times 7?", "12 × 7 is 84."), ("one plus one equals", "1 + 1 is 2."), ("what is 15% of 240", "15% of 240 is 36."), ("twenty five percent of eighty", "25% of 80 is 20."), ("10 divided by 4", "10 ÷ 4 is 2.5."), ("calculate (2 + 3) * 4", "(2 + 3) × 4 is 20."),
        ("square root of 81", "√81 is 9."), ("5 squared", "5^2 is 25."), ("2 to the power of 10", "2^10 is 1024."), ("10 / 3", "10 ÷ 3 is about 3.333333."), ("1,000 x 250", "1000 × 250 is 250,000."), ("200 + 10%", "200 + 10% is 220."), ("5 / 0", "You can’t divide by zero."), ("7 minus 12", "7 − 12 is -5."), ("0.1 + 0.2", "0.1 + 0.2 is 0.3."), ("3.5 times 2", "3.5 × 2 is 7."), ("How much is 8 x 8 equal to?", "8 × 8 is 64.") })
    { var r = Calculator.TryAnswer(q); if (r != a) throw new Exception($"{q} → {r}, expected {a}"); if (P(q) is not Sum) throw new Exception(q + " routed to " + P(q)); }
    foreach (var q in new[] { "12/25/2026", "24/7", "5", "what is a plus sign", "note: 2 + 2", "volume 40", "timer for 5 minutes", "e4", "what is 9 to 5", "what do you do for fun", "what to do", "I ate too much" }) if (P(q) is Sum s) throw new Exception(q + " → " + s.Answer);
    Eq("12 times 7 is 84.", Calculator.Speak("12 × 7 is 84."));
});
await T("wording: durations", () => { Eq("1-hour 30-minute", Durations.Adjective(Min(90))); Eq("1 hour, 5 minutes and 2 seconds", Durations.Say(TimeSpan.FromSeconds(3902))); Eq("5-second", Durations.Adjective(TimeSpan.FromSeconds(5))); });
await T("timers: absolute deadlines, fire exactly once", () =>
{
    using var x = new Rig(noon); int fired = 0; x.Timers.Fired += _ => fired++;
    x.Timers.Add("", TimerKind.Timer, x.Clock.GetUtcNow() + TimeSpan.FromSeconds(5)); x.Clock.Add(4.9); x.Timers.Tick(); Eq(0, fired); x.Clock.Add(.2); x.Timers.Tick(); x.Timers.Tick(); Eq(1, fired); Eq(0, x.Store.Timers().Count);
});
await T("timers: restart keeps running timers and reports missed ones once", () =>
{
    var path = Path.GetTempFileName(); var clock = new FakeClock(noon);
    using (var s = new Store(path)) { var a = new TimerService(s, clock); a.Add("short", TimerKind.Timer, noon + Min(1)); a.Add("long", TimerKind.Timer, noon + Min(60)); }
    clock.Add(600); int missed = 0;
    using (var s = new Store(path)) { var b = new TimerService(s, clock); b.Missed += l => { missed += l.Count; Eq("short", l[0].Label); }; b.Restore(); Eq(1, b.Items.Count); Eq(noon + Min(60), b.Items[0].Due); }
    using (var s = new Store(path)) { var c = new TimerService(s, clock); c.Missed += _ => missed++; c.Restore(); Eq(1, c.Items.Count); }
    Eq(1, missed);
});
await Test("conversation: set, confirm, cancel", async () =>
{
    using var x = new Rig(noon); await x.A.Submit("Jarvis, set a timer for ten minutes"); Eq(1, x.Timers.Items.Count); await x.Speech.Idle(); Eq("Timer set for 10 minutes.", x.Sink.Played[^1]);
    await x.A.Submit("Cancel that timer"); Eq(0, x.Timers.Items.Count); await x.Speech.Idle(); Eq("Cancelled the 10-minute timer.", x.Sink.Played[^1]);
});
await Test("conversation: ambiguous cancel asks one question", async () =>
{
    using var x = new Rig(noon); await x.A.Submit("set a pasta timer for 9 minutes"); await x.A.Submit("set a tea timer for 3 minutes"); await x.A.Submit("cancel the timer"); Eq(2, x.Timers.Items.Count); Ok(x.Last.StartsWith("Which one")); await x.A.Submit("the pasta one"); Eq(1, x.Timers.Items.Count); Eq("tea", x.Timers.Items[0].Label);
});
await Test("playback: interrupting drops queued speech for good", async () =>
{
    using var x = new Rig(noon); x.Sink.Delay = 60; x.Ai.Pieces = [.. Enumerable.Range(1, 6).Select(i => $"Sentence number {i} is here. ")]; x.Settings.AiProvider = "local"; x.Settings.AiModel = "m";
    await x.A.Submit("tell me a long story"); while (x.Sink.Played.Count < 2) await Task.Delay(5);
    await x.A.Submit("what time is it"); await x.Speech.Idle(); await Task.Delay(150);
    int at = x.Sink.Played.FindIndex(p => p.StartsWith("It’s ")); Ok(at > 0); Eq(x.Sink.Played.Count - 1, at); Eq(1, x.Sink.MaxOverlap);
});
await Test("playback: late AI results from a cancelled turn are discarded", async () =>
{
    using var x = new Rig(noon); x.Settings.AiProvider = "local"; x.Settings.AiModel = "m"; x.Ai.Gate = new(); x.Ai.Pieces = ["Too late."];
    var old = x.A.Submit("a slow question"); await Task.Delay(30); await x.A.Submit("what time is it"); x.Ai.Gate.SetResult(); await old; await x.Speech.Idle(); Ok(!x.Entries.Any(e => e.Text.Contains("Too late"))); Ok(!x.Sink.Played.Contains("Too late."));
});
await Test("playback: timer alert waits while the microphone is open", async () =>
{
    using var x = new Rig(noon); await x.A.Submit("timer for 5 seconds"); await x.Speech.Idle(); x.A.BeginListening(); x.Clock.Add(6); x.Timers.Tick(); await Task.Delay(40); Ok(!x.Sink.Played.Contains("Time’s up.")); Eq(1, x.Alerts); x.A.EndListening(); await x.Speech.Idle(); Eq("Time’s up.", x.Sink.Played[^1]);
});
await Test("cues: recording used when valid, speech when missing or damaged", async () =>
{
    var d = Directory.CreateTempSubdirectory().FullName; Directory.CreateDirectory(d + "/rowan"); var lib = new CueLibrary(d);
    Ok(lib.Recording("timer", Role.Rowan) is null); File.WriteAllText(d + "/rowan/timer.wav", "junk"); Ok(lib.Recording("timer", Role.Rowan) is null);
    File.WriteAllBytes(d + "/rowan/timer.wav", new PcmClip([.. Enumerable.Range(0, 4800).Select(i => (short)(8000 * Math.Sin(i * .05)))], 48000).ToWav()); Ok(lib.Recording("timer", Role.Rowan) is { Rate: 48000 }); Ok(lib.Recording("timer", Role.Ellis) is null);
    var synth = new FakeSynth(); var sink = new FakeSink(); var s = new Settings { Ensemble = true }; var q = new SpeechQueue(synth, sink, lib, () => s); q.SayCue("timer"); await q.Idle(); Eq(0, synth.Calls); q.SayCue("cancelled"); await q.Idle(); Eq(1, synth.Calls); Eq(Role.Rowan, synth.LastRole);
    s.Ensemble = false; q.SayCue("timer"); await q.Idle(); Eq(2, synth.Calls); Eq(Role.Ellis, synth.LastRole);
});
await T("cast: saved voice wins, missing voice is flagged, one shared voice works", () =>
{
    InstalledVoice[] v = [new("d", "David", "en-US", "Male"), new("z", "Zira", "en-US", "Female"), new("g", "George", "en-GB", "Male")]; var def = VoiceCast.Defaults();
    Eq("g", VoiceCast.Resolve(Role.Ellis, def[Role.Ellis], v, out var miss)!.Id); Ok(!miss); Eq("z", VoiceCast.Resolve(Role.Mira, def[Role.Mira], v, out _)!.Id); def[Role.Mira].VoiceId = "gone"; Ok(VoiceCast.Resolve(Role.Mira, def[Role.Mira], v, out miss) != null); Ok(miss);
    Eq("d", VoiceCast.Resolve(Role.Rowan, def[Role.Rowan], v[..1], out _)!.Id); Ok(VoiceCast.Resolve(Role.Ellis, def[Role.Ellis], [], out miss) is null);
});
await T("voices: natural default, old settings move over, hand-picked voices stay", () =>
{
    var f = Path.GetTempFileName(); File.WriteAllText(f, "{\"voices\":{\"Ellis\":{\"provider\":\"windows\",\"voiceId\":\"\"},\"Mira\":{\"provider\":\"windows\",\"voiceId\":\"zira\"}}}"); var s = Settings.Load(f);
    Eq("natural", s.Voices[Role.Ellis].Provider); Eq("windows", s.Voices[Role.Mira].Provider); s.Voices[Role.Ellis].Provider = "windows"; s.Save(f); Eq("windows", Settings.Load(f).Voices[Role.Ellis].Provider);
    Eq("builtin", s.AiProvider); var half = Path.GetTempFileName(); File.WriteAllText(half, "{\"aiProvider\":\"hosted\",\"aiModel\":\"\"}"); Eq("builtin", Settings.Load(half).AiProvider); File.WriteAllText(half, "{\"aiProvider\":\"local\",\"aiModel\":\"llama3.2\"}"); Eq("local", Settings.Load(half).AiProvider); Eq(0, NaturalVoices.IndexOf("", Role.Ellis)); Eq("bf_emma", NaturalVoices.All[NaturalVoices.IndexOf("gone", Role.Mira)].Id);
});
await T("settings: role mapping survives a restart; damaged file is kept aside", () =>
{
    var f = Path.GetTempFileName(); var s = new Settings { ActiveRole = Role.Mira }; s.Voices[Role.Mira].VoiceId = "z"; s.Apps["Chrome"] = "x"; s.Save(f); var r = Settings.Load(f); Eq(Role.Mira, r.ActiveRole); Eq("z", r.Voices[Role.Mira].VoiceId); Ok(r.Apps.ContainsKey("chrome"));
    File.WriteAllText(f, "{oops"); Eq(Role.Ellis, Settings.Load(f).ActiveRole); Ok(File.Exists(f + ".damaged"));
});
await Test("approval: cancelled file move leaves everything unchanged", async () =>
{
    using var x = new Rig(noon); var (a, b, f) = x.Files(); await x.A.Submit($"move \"{f}\" to \"{b}\""); Ok(x.Gate.Pending != null); Ok(File.Exists(f)); await x.A.Submit("cancel"); Ok(x.Gate.Pending is null); Ok(File.Exists(f)); Eq(0, Directory.GetFiles(b).Length);
});
await Test("approval: approved move runs once; voice “yes” is not enough", async () =>
{
    using var x = new Rig(noon); var (a, b, f) = x.Files(); await x.A.Submit($"move \"{f}\" to \"{b}\""); await x.A.Submit("yes"); Ok(File.Exists(f)); var id = x.Gate.Pending!.Id; await x.A.ConfirmPending(id); Ok(!File.Exists(f)); Ok(File.Exists(Path.Combine(b, "a.txt"))); Eq<string?>(null, await x.Gate.Approve(id));
});
await Test("approval: expires after 30 seconds", async () =>
{
    using var x = new Rig(noon); var (a, b, f) = x.Files(); await x.A.Submit($"move \"{f}\" to \"{b}\""); var id = x.Gate.Pending!.Id; x.Clock.Add(29); x.Gate.Tick(); Ok(x.Gate.Pending != null); x.Clock.Add(1.1); await x.A.ConfirmPending(id); Ok(File.Exists(f)); Ok(x.Last.Contains("expired"));
});
await Test("approval: invalid if the file changes meanwhile", async () =>
{
    using var x = new Rig(noon); var (a, b, f) = x.Files(); await x.A.Submit($"move \"{f}\" to \"{b}\""); File.WriteAllText(f, "changed content"); await x.A.ConfirmPending(x.Gate.Pending!.Id); Ok(File.Exists(f)); Ok(x.Last.Contains("changed after"));
});
await Test("approval: power, close and first app launch all wait", async () =>
{
    using var x = new Rig(noon); await x.A.Submit("shut down my pc"); Eq(0, x.Pc.Log.Count); await x.A.Submit("close notepad"); Eq(0, x.Pc.Log.Count); await x.A.Submit("open Chrome"); Eq(0, x.Pc.Log.Count); await x.A.ConfirmPending(x.Gate.Pending!.Id); Eq("launch Chrome", x.Pc.Log[0]); await x.A.Submit("open chrome"); Eq(2, x.Pc.Log.Count);
});
await Test("setup: plugins folder asks once, then remembers", async () =>
{
    using var x = new Rig(noon); x.Pc.Folder = Path.GetTempPath(); await x.A.Submit("Open my plugins folder"); await x.A.Submit("Open my plugins folder"); Eq(1, x.Pc.Picks); Eq(2, x.Pc.Log.Count);
});
await T("speech text: names, versions, links and paths", () =>
{
    Eq("Jarvis runs bee zee on one point twenty-one point four.", SpeechText.ForSpeech("J.A.R.V.I.S. runs BZ on 1.21.4.")); Eq("Minecraft one point twenty-one is out", SpeechText.ForSpeech("Minecraft 1.21 is out")); Eq("It is 1.21 metres", SpeechText.ForSpeech("It is 1.21 metres"));
    Eq("See the link on screen and the path on screen", SpeechText.ForSpeech(@"See https://a.b/c and C:\Users\me\x.txt"));
});
await T("streaming: clauses split without breaking numbers or code", () =>
{
    var c = new ClauseSplitter(); var o = new List<string>(); foreach (var ch in "It costs 3.50 today. Dr. Who agrees! ```a. b.``` Done") o.AddRange(c.Push(ch.ToString())); if (c.Flush() is { } l) o.Add(l); Eq("It costs 3.50 today.|Dr. Who agrees!|```a. b.``` Done", string.Join('|', o));
});
await T("privacy: secrets and addresses are redacted", () =>
{
    var r = Redactor.Clean("login from 10.0.0.7:25565 token=abc123 rcon.password=hunter2 me@x.io sk-ABCDEFGHIJKLMNOP1234 ver 1.21.4"); foreach (var bad in new[] { "10.0.0.7", "abc123", "hunter2", "me@x.io", "ABCDEFGH" }) Ok(!r.Contains(bad), bad); Ok(r.Contains("1.21.4"));
});
await T("privacy: remote AI needs opt-in and https", () =>
{
    var s = new Settings { AiProvider = "hosted", AiModel = "m", AiUrl = "https://api.example.com/v1" }; Ok(ChatCompletions.Problem(s) != null); s.AllowRemote = true; Ok(ChatCompletions.Problem(s) is null); s.AiUrl = "http://api.example.com/v1"; Ok(ChatCompletions.Problem(s) != null); s.AiUrl = "http://localhost:11434/v1"; s.AllowRemote = false; Ok(ChatCompletions.Problem(s) is null);
});
await Test("AI: streams from a real local HTTP server", async () =>
{
    using var l = new HttpListener(); int port = Random.Shared.Next(20000, 50000); l.Prefixes.Add($"http://localhost:{port}/"); l.Start();
    var srv = Task.Run(async () => { var c = await l.GetContextAsync(); foreach (var p in new[] { "Hello", " there." }) await c.Response.OutputStream.WriteAsync(Encoding.UTF8.GetBytes($"data: {{\"choices\":[{{\"delta\":{{\"content\":\"{p}\"}}}}]}}\n\n")); await c.Response.OutputStream.WriteAsync("data: [DONE]\n\n"u8.ToArray()); c.Response.Close(); });
    var s = new Settings { AiProvider = "local", AiModel = "m", AiUrl = $"http://localhost:{port}/v1" }; var got = ""; await foreach (var p in new ChatCompletions(new HttpClient(), () => s, () => null).StreamAsync([("user", "hi")], default)) got += p; Eq("Hello there.", got);
});
await T("listening: utterance ends after a pause, silence never triggers", () =>
{
    var d = new EndpointDetector(16000); short[] B(double amp) => [.. Enumerable.Range(0, 480).Select(i => (short)(amp * Math.Sin(i * .2)))]; for (int i = 0; i < 200; i++) Ok(d.Push(B(60)) is null); short[]? u = null; for (int i = 0; i < 40; i++) Ok(d.Push(B(5000)) is null); for (int i = 0; i < 60 && u is null; i++) u = d.Push(B(60)); Ok(u is { Length: > 19000 and < 45000 });
});
await T("server log: factual local summary", () =>
{
    var s = ServerLog.Summarize(["[12:00:00] [Server thread/INFO]: Starting minecraft server version 1.21.4", "[12:00:09] [Server thread/INFO]: Done (8.1s)! For help", "[12:01:00] [Server thread/INFO]: Steve joined the game", "[12:02:00] [Server thread/ERROR]: Could not load plugin from 10.1.2.3", "[12:02:01] [Server thread/WARN]: x"]); Ok(s.Contains("1.21.4") && s.Contains("1 error, 1 warning, 1 player") && !s.Contains("10.1.2.3"));
});
await T("performance: quality follows hardware and steps down when slow", () =>
{
    Eq("Low", Quality.Pick("auto", 4, 8, 2, false).Name); Eq("Balanced", Quality.Pick("auto", 8, 16, 2, false).Name); Eq("High", Quality.Pick("auto", 16, 32, 2, false).Name); Eq("Balanced", Quality.Pick("auto", 16, 32, 2, true).Name); Eq("Low", Quality.Pick("auto", 16, 32, 0, false).Name);
    var g = new FrameGovernor(); int drops = 0; for (int i = 0; i < 60; i++) if (g.Report(30, 30)) drops++; Eq(1, drops); for (int i = 0; i < 500; i++) Ok(!g.Report(5, 30));
});
await T("performance: one orb frame fits its budget on this machine", () =>
{
    foreach (var q in new[] { Quality.Low, Quality.Balanced, Quality.High }) { var o = new OrbRenderer(q.Pixels, q.Points); for (int i = 0; i < 5; i++) o.Render(i, 0, 1); var sw = Stopwatch.StartNew(); for (int i = 0; i < 20; i++) o.Render(i, .2f, 1); double ms = sw.Elapsed.TotalMilliseconds / 20; Console.WriteLine($"      {q.Name}: {ms:0.0} ms of {1000.0 / q.Fps:0} ms"); Ok(ms < 1000.0 / q.Fps); }
});
await T("storage: history export, delete and awkward text", () =>
{
    using var x = new Rig(noon); x.Store.AddHistory("You", "it's \"quoted\"; DROP TABLE notes; ünï 🙂"); Eq("it's \"quoted\"; DROP TABLE notes; ünï 🙂", x.Store.History()[0].Text); Ok(x.Store.Export().Contains("history")); x.Store.ClearHistory(); Eq(0, x.Store.History().Count); x.Store.Add(true, "a"); x.Store.Clear(true); Eq(0, x.Store.List(true).Count);
});
Console.WriteLine($"\n{pass} passed, {fail} failed"); return fail;

sealed class FakeClock(DateTimeOffset t) : TimeProvider { DateTimeOffset _t = t; public override DateTimeOffset GetUtcNow() => _t.ToUniversalTime(); public void Add(double s) => _t += TimeSpan.FromSeconds(s); }
sealed class FakeSynth : ISynth { public int Calls; public Role LastRole; public static readonly System.Collections.Concurrent.ConcurrentDictionary<PcmClip, string> Text = new(ReferenceEqualityComparer.Instance as IEqualityComparer<PcmClip>); public Task<PcmClip?> SynthAsync(string t, Role r, CancellationToken ct) { Calls++; LastRole = r; var c = new PcmClip(new short[8], 22050); Text[c] = t; return Task.FromResult<PcmClip?>(c); } }
sealed class FakeSink : IAudioSink
{
    public List<string> Played = []; public int Delay = 0, MaxOverlap; int _now;
    public async Task PlayAsync(PcmClip c, int v, CancellationToken ct) { MaxOverlap = Math.Max(MaxOverlap, ++_now); try { Played.Add(FakeSynth.Text.GetValueOrDefault(c, "[recording]")); if (Delay > 0) await Task.Delay(Delay, ct); } finally { _now--; } }
}
sealed class FakeAi(Func<Settings> s) : IAi
{
    public string[] Pieces = []; public TaskCompletionSource? Gate; public string? Problem() => ChatCompletions.Problem(s()); public string? Describe() => ChatCompletions.Problem(s()) is null ? "fake" : null;
    public async IAsyncEnumerable<string> StreamAsync(IReadOnlyList<(string Role, string Text)> m, [EnumeratorCancellation] CancellationToken ct) { if (Gate != null) await Gate.Task; foreach (var p in Pieces) { await Task.Yield(); yield return p; } }
}
sealed class FakePc : IDesktop
{
    public List<string> Log = []; public string? Folder; public int Picks;
    public AppMatch? FindApp(string n) => n.Equals("chrome", StringComparison.OrdinalIgnoreCase) ? new("Chrome", "id") : null; public void Launch(AppMatch a) => Log.Add("launch " + a.Name);
    public IReadOnlyList<OpenWindow> FindWindows(string n) => [new(1, n, n)]; public void RequestClose(OpenWindow w) => Log.Add("close"); public string? KnownFolder(string n) => null; public void OpenPath(string p) => Log.Add("open " + p); public void OpenUrl(string u) => Log.Add(u); public void OpenInChrome(string u) => Log.Add("chrome " + u);
    public int Volume { get; set; } = 50; public bool Muted { get; set; } public void Media(MediaOp o) => Log.Add("media"); public void Power(PowerOp o) => Log.Add("power"); public Snapshot Stats() => new(5, 4, 16, null, false, []);
    public Task<string?> PickFolder(string t) { Picks++; return Task.FromResult(Folder); } public Task<string?> PickFile(string t, string f) => Task.FromResult<string?>(null);
}
sealed class Rig : IDisposable
{
    public FakeClock Clock; public Store Store; public TimerService Timers; public ApprovalGate Gate; public FakeSink Sink = new(); public SpeechQueue Speech; public FakePc Pc = new(); public Settings Settings = new() { AskFirst = true }; public FakeAi Ai; public Assistant A; public List<Entry> Entries = []; public int Alerts; public string Last => Entries[^1].Text;
    public Rig(DateTimeOffset now)
    {
        Clock = new(now); Store = new(Path.GetTempFileName()); Timers = new(Store, Clock); Gate = new(Clock); Speech = new(new FakeSynth(), Sink, new CueLibrary(), () => Settings); Ai = new(() => Settings);
        A = new(Store, Timers, Gate, Speech, Pc, Ai, () => Settings, () => { }, Clock); A.EntryAdded += Entries.Add; A.Alert += (_, _) => Alerts++;
    }
    public (string, string, string) Files() { var a = Directory.CreateTempSubdirectory().FullName; var b = Directory.CreateTempSubdirectory().FullName; var f = Path.Combine(a, "a.txt"); File.WriteAllText(f, "x"); return (a, b, f); }
    public void Dispose() => Store.Dispose();
}
