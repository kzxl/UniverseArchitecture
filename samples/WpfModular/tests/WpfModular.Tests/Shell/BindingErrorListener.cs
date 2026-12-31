using System.Diagnostics;

namespace WpfModular.Tests.Shell;

/// <summary>
/// Thu lỗi binding của WPF (mức Error) phát ra trên thread hiện tại.
/// Lọc theo thread vì listener là toàn cục.
/// </summary>
internal sealed class BindingErrorListener : TraceListener
{
    private readonly int _thread = Environment.CurrentManagedThreadId;
    private readonly SourceLevels _previousLevel;
    private readonly List<string> _errors = [];

    public BindingErrorListener()
    {
        PresentationTraceSources.Refresh();
        var source = PresentationTraceSources.DataBindingSource;
        _previousLevel = source.Switch.Level;
        source.Switch.Level = SourceLevels.Error;
        source.Listeners.Add(this);
    }

    public IReadOnlyList<string> Errors
    {
        get
        {
            lock (_errors)
                return [.. _errors];
        }
    }

    public override void TraceEvent(TraceEventCache? eventCache, string source, TraceEventType eventType, int id, string? message) =>
        Record(eventType, message);

    public override void TraceEvent(
        TraceEventCache? eventCache, string source, TraceEventType eventType, int id, string? format, params object?[]? args) =>
        Record(eventType, args is { Length: > 0 } && format is not null ? string.Format(format, args) : format);

    public override void Write(string? message)
    {
    }

    public override void WriteLine(string? message)
    {
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            var source = PresentationTraceSources.DataBindingSource;
            source.Listeners.Remove(this);
            source.Switch.Level = _previousLevel;
        }

        base.Dispose(disposing);
    }

    private void Record(TraceEventType eventType, string? message)
    {
        if (Environment.CurrentManagedThreadId != _thread || eventType > TraceEventType.Error)
            return;

        lock (_errors)
            _errors.Add(message ?? "(no message)");
    }
}
