namespace Jarvis.Core;

/// <summary>How much work the orb does. Chosen from the PC's hardware, then lowered automatically if frames run late.</summary>
public sealed record Quality(string Name, int Pixels, int Points, int Fps, int IdleFps)
{
    public static readonly Quality Low = new("Low", 440, 360, 24, 12), Balanced = new("Balanced", 640, 620, 30, 20), High = new("High", 860, 860, 40, 24);
    public static Quality Pick(string setting, int threads, double ramGb, int gpuTier, bool onBattery) => setting switch
    {
        "low" => Low, "balanced" => Balanced, "high" => High,
        _ => gpuTier < 2 || threads <= 4 || ramGb < 7 ? Low : onBattery || threads < 12 || ramGb < 15 ? Balanced : High
    };
    public Quality? Lower() => Name switch { "High" => Balanced, "Balanced" => Low, _ => null };
}

/// <summary>Steps quality down when rendering keeps using too much of its time budget.</summary>
public sealed class FrameGovernor
{
    int _late;
    public bool Report(double renderMs, int fps)
    {
        _late = renderMs > 1000.0 / fps * 0.5 ? _late + 1 : Math.Max(0, _late - 2);
        if (_late < 45) return false;
        _late = 0; return true;
    }
}

public static class SpeechModels
{
    public sealed record Model(string Name, string Url, string Sha256, int Megabytes);
    const string Base = "https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-";
    public static readonly Model Tiny = new("tiny.en", Base + "tiny.en.bin", "921e4cf8686fdd993dcd081a5da5b6c365bfde1162e72b08d75ac75289920b1f", 78);
    public static readonly Model Standard = new("base.en", Base + "base.en.bin", "a03779c86df3323075f5e796cb2ce5029f00ec8869eee3fdfb897afe36c6d002", 148);
    public static Model Pick(string setting, int threads, double ramGb) => setting switch { "tiny.en" => Tiny, "base.en" => Standard, _ => threads <= 4 || ramGb < 7 ? Tiny : Standard };
    public static int Threads(int logical) => Math.Clamp(logical / 2, 1, 6);
}
