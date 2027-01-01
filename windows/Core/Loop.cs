using System.Collections.Concurrent;

namespace VoiceDive;

/// <summary>One thread that runs what is posted to it, in order. The app uses its window thread for this; tools and tests use one of these.</summary>
public sealed class Loop : SynchronizationContext
{
    readonly BlockingCollection<(SendOrPostCallback, object?)> queue = [];
    /// <summary>What arrives after the work is over has nobody left to run it, and is dropped.</summary>
    public override void Post(SendOrPostCallback d, object? state) { try { queue.Add((d, state)); } catch (InvalidOperationException) { } }
    public override void Send(SendOrPostCallback d, object? state) { if (Current == this) { d(state); return; } using var e = new ManualResetEventSlim(); Post(_ => { try { d(state); } finally { e.Set(); } }, null); e.Wait(); }
    /// <summary>Runs the work here, with everything it awaits coming back to this thread.</summary>
    public static T Run<T>(Func<Task<T>> work)
    {
        var l = new Loop(); var was = Current; SetSynchronizationContext(l);
        try { var t = work(); t.ContinueWith(_ => l.queue.CompleteAdding(), TaskScheduler.Default); foreach (var (d, s) in l.queue.GetConsumingEnumerable()) d(s); return t.GetAwaiter().GetResult(); }
        finally { SetSynchronizationContext(was); }
    }
}
