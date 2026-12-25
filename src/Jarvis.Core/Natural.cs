using System.Text;

namespace Jarvis.Core;

/// <summary>The Kokoro neural voices bundled with JARVIS. The weights are Apache 2.0 and run on this PC.</summary>
public static class NaturalVoices
{
    public sealed record Voice(string Id, string Name, bool British, bool Female);
    /// <summary>Order matches the speakers inside natural/voices.bin.</summary>
    public static readonly Voice[] All =
    [
        new("bm_george", "George: British, warm", true, false), new("bm_fable", "Fable: British, bright", true, false), new("bm_daniel", "Daniel: British, crisp", true, false), new("bm_lewis", "Lewis: British, deep", true, false),
        new("am_michael", "Michael: American, calm", false, false), new("am_fenrir", "Fenrir: American, strong", false, false), new("am_puck", "Puck: American, lively", false, false),
        new("af_heart", "Heart: American, warm", false, true), new("af_bella", "Bella: American, expressive", false, true), new("bf_emma", "Emma: British, clear", true, true),
    ];
    public const string ModelUrl = "https://huggingface.co/onnx-community/Kokoro-82M-v1.0-ONNX/resolve/main/onnx/model.onnx";
    public const string ModelSha256 = "8fbea51ea711f2af382e88c833d9e288c6dc82ce5e98421ea61c058ce21a34cb";
    public const int ModelMegabytes = 326;
    public static string DefaultFor(Role r) => r switch { Role.Mira => "bf_emma", Role.Rowan => "bm_fable", _ => "bm_george" };
    public static int IndexOf(string id, Role role) { int i = Array.FindIndex(All, v => v.Id == id); return i >= 0 ? i : Array.FindIndex(All, v => v.Id == DefaultFor(role)); }
    public static float Speed(int wordsPerMinute) => Math.Clamp(wordsPerMinute / 155f, 0.6f, 1.7f);

    /// <summary>
    /// Description fields the speech engine expects. ONNX files are protobuf, where appending a repeated field to the end is valid,
    /// so the published weights stay byte-for-byte unchanged in front of this.
    /// </summary>
    public static byte[] ModelMetadata()
    {
        var ms = new MemoryStream();
        void Len(int n) { while (n > 127) { ms.WriteByte((byte)(n & 127 | 128)); n >>= 7; } ms.WriteByte((byte)n); }
        void Put(string k, string v)
        {
            var a = Encoding.UTF8.GetBytes(k); var b = Encoding.UTF8.GetBytes(v);
            ms.WriteByte(0x72); int inner = 2 + a.Length + 1 + (b.Length > 127 ? 2 : 1) + b.Length;   // ModelProto.metadata_props = 14
            Len(inner); ms.WriteByte(0x0A); Len(a.Length); ms.Write(a); ms.WriteByte(0x12); Len(b.Length); ms.Write(b);
        }
        Put("model_type", "kokoro"); Put("language", "English"); Put("has_espeak", "1"); Put("sample_rate", "24000"); Put("version", "1"); Put("voice", "gmw/en"); Put("style_dim", "510,1,256");
        Put("n_speakers", All.Length.ToString()); Put("speaker_names", string.Join(',', All.Select(v => v.Id)));
        return ms.ToArray();
    }
}
