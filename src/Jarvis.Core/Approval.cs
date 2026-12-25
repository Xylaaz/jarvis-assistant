using System.Security.Cryptography;
using System.Text;

namespace Jarvis.Core;

public enum ApprovalResult { Approved, Cancelled, Expired, Changed }

/// <summary>One pending action. The run delegate is only reachable through <see cref="ApprovalGate.Approve"/>.</summary>
public sealed class PendingAction(string title, string target, string consequence, string confirmLabel, Func<string> fingerprint, Func<Task<string>> run, DateTimeOffset expires)
{
    public Guid Id { get; } = Guid.NewGuid();
    public string Title => title;
    public string Target => target;
    public string Consequence => consequence;
    public string ConfirmLabel => confirmLabel;
    public DateTimeOffset Expires => expires;
    internal string Hash { get; } = Digest(fingerprint());
    internal bool Unchanged => Hash == Digest(fingerprint());
    internal Task<string> Run() => run();
    static string Digest(string s) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(s)));
}

public sealed class ApprovalGate(TimeProvider clock)
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(30);
    readonly object _gate = new();
    public PendingAction? Pending { get; private set; }
    /// <summary>Null when the card should disappear.</summary>
    public event Action<PendingAction?>? Changed;
    public event Action<PendingAction, ApprovalResult>? Closed;

    /// <param name="fingerprint">Describes everything the user is agreeing to. Re-evaluated at approval time.</param>
    public PendingAction Request(string title, string target, string consequence, string confirmLabel, Func<string> fingerprint, Func<Task<string>> run)
    {
        Cancel();
        var p = new PendingAction(title, target, consequence, confirmLabel, fingerprint, run, clock.GetUtcNow() + Lifetime);
        lock (_gate) Pending = p;
        Changed?.Invoke(p);
        return p;
    }
    PendingAction? Take(Guid? id)
    {
        lock (_gate) { var p = Pending; if (p is null || id is Guid g && g != p.Id) return null; Pending = null; return p; }
    }
    public bool Cancel(Guid? id = null) => Close(Take(id), ApprovalResult.Cancelled);
    bool Close(PendingAction? p, ApprovalResult r) { if (p is null) return false; Changed?.Invoke(null); Closed?.Invoke(p, r); return true; }

    public void Tick() { if (Pending is { } p && clock.GetUtcNow() >= p.Expires) Close(Take(p.Id), ApprovalResult.Expired); }

    /// <summary>Runs the action once. Returns null if it was no longer valid.</summary>
    public async Task<string?> Approve(Guid id)
    {
        var p = Take(id);
        if (p is null) return null;
        var result = clock.GetUtcNow() >= p.Expires ? ApprovalResult.Expired : p.Unchanged ? ApprovalResult.Approved : ApprovalResult.Changed;
        Close(p, result);
        return result == ApprovalResult.Approved ? await p.Run() : null;
    }
}
