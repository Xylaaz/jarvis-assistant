namespace Jarvis.Core;

/// <summary>Timers use absolute deadlines, so sleep, restarts and slow ticks cannot make them drift.</summary>
public sealed class TimerService(Store store, TimeProvider clock)
{
    readonly object _gate = new();
    List<TimerItem> _items = [];
    public event Action<TimerItem>? Fired;
    /// <summary>Raised once for each item that came due while Jarvis was not running.</summary>
    public event Action<IReadOnlyList<TimerItem>>? Missed;
    public DateTimeOffset Now => clock.GetUtcNow();
    public IReadOnlyList<TimerItem> Items { get { lock (_gate) return [.. _items]; } }

    public void Restore()
    {
        List<TimerItem> late;
        lock (_gate)
        {
            _items = store.Timers();
            late = _items.FindAll(t => t.Due <= Now);
            foreach (var t in late) { store.RemoveTimer(t.Id); _items.Remove(t); }
        }
        if (late.Count > 0) Missed?.Invoke(late);
    }
    public TimerItem Add(string label, TimerKind kind, DateTimeOffset due)
    {
        lock (_gate) { var t = store.AddTimer(label, kind, due, Now); _items.Add(t); _items.Sort((a, b) => a.Due.CompareTo(b.Due)); return t; }
    }
    public bool Cancel(long id)
    {
        lock (_gate) { if (_items.RemoveAll(t => t.Id == id) == 0) return false; store.RemoveTimer(id); return true; }
    }
    public void Tick()
    {
        List<TimerItem> due;
        lock (_gate)
        {
            due = _items.FindAll(t => t.Due <= Now);
            foreach (var t in due) { store.RemoveTimer(t.Id); _items.Remove(t); }
        }
        foreach (var t in due) Fired?.Invoke(t);
    }
}
