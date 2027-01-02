namespace Mania.Common.Ai;

/// <summary>
/// Keeps the shared Ollama running for as long as a program needs it: starts it when the program opens, and again if it
/// stops for any reason, such as an older Mania program closing the one it had started. Every program whose AI is Ollama
/// has one, from when it opens until it closes.
/// </summary>
public sealed class OllamaKeeper : IDisposable
{
    /// <summary>How often Ollama is looked for, and the longest wait once it has failed to start several times.</summary>
    private static readonly TimeSpan Usual = TimeSpan.FromSeconds(10), Longest = TimeSpan.FromMinutes(5);

    private readonly CancellationTokenSource _closing = new();

    /// <param name="needed">The Ollama to keep running; null while the program has no use for it or there is none to start. Asked each time, as the user may change engine.</param>
    public OllamaKeeper(Func<OllamaLocal?> needed) : this(needed, Usual)
    {
    }

    internal OllamaKeeper(Func<OllamaLocal?> needed, TimeSpan every) => _ = Task.Run(() => KeepAsync(needed, every, _closing.Token));

    private static async Task KeepAsync(Func<OllamaLocal?> needed, TimeSpan every, CancellationToken ct)
    {
        var wait = every;
        while (!ct.IsCancellationRequested)
        {
            try
            {
                var fine = needed() is not { } ollama || await ollama.EnsureRunningAsync(ct).ConfigureAwait(false);
                // One that can't start is not tried every few seconds for ever.
                wait = fine ? every : TimeSpan.FromTicks(Math.Min(wait.Ticks * 2, Math.Max(every.Ticks, Longest.Ticks)));
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                return;
            }
            catch (Exception)
            {
                // Settings that can't be read at this moment, say. Keeping Ollama running must never stop the program.
                wait = TimeSpan.FromTicks(Math.Min(wait.Ticks * 2, Math.Max(every.Ticks, Longest.Ticks)));
            }
            try
            {
                await Task.Delay(wait, ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
        }
    }

    /// <summary>Stops looking. Letting go of Ollama itself is for its own Dispose.</summary>
    public void Dispose() => _closing.Cancel();
}
