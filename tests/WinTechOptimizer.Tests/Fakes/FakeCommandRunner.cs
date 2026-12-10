using System.Text;
using System.Text.RegularExpressions;
using WinTechOptimizer.Models;
using WinTechOptimizer.Services;

namespace WinTechOptimizer.Tests.Fakes;

public sealed record RecordedCommand(
    ProcessRunRequest Request,
    string DecodedPowerShellScript,
    bool IsAsync)
{
    public string EffectiveText => string.IsNullOrEmpty(DecodedPowerShellScript)
        ? $"{Request.FileName} {Request.Arguments}".Trim()
        : DecodedPowerShellScript;
}

public sealed partial class FakeCommandRunner : ICommandRunner
{
    private readonly List<RecordedCommand> _commands = [];
    private readonly List<Func<RecordedCommand, IProgress<ProcessProgressUpdate>?, CancellationToken, Task<ProcessExecutionResult?>>> _handlers = [];
    private readonly object _lock = new();

    public IReadOnlyList<RecordedCommand> Commands
    {
        get
        {
            lock (_lock)
                return _commands.ToList();
        }
    }

    public ProcessExecutionResult DefaultResult { get; set; } =
        new(0, string.Empty, string.Empty, false, false, false, TimeSpan.FromMilliseconds(5));

    public void AddHandler(Func<RecordedCommand, ProcessExecutionResult?> handler)
    {
        _handlers.Add((cmd, _, _) => Task.FromResult(handler(cmd)));
    }

    public void AddAsyncHandler(Func<RecordedCommand, IProgress<ProcessProgressUpdate>?, CancellationToken, Task<ProcessExecutionResult?>> handler)
    {
        _handlers.Add(handler);
    }

    public ProcessExecutionResult Run(ProcessRunRequest request)
    {
        var recorded = Record(request, isAsync: false);
        foreach (var handler in _handlers)
        {
            var res = handler(recorded, null, CancellationToken.None).GetAwaiter().GetResult();
            if (res is not null) return res;
        }
        return DefaultResult;
    }

    public async Task<ProcessExecutionResult> RunAsync(
        ProcessRunRequest request,
        IProgress<ProcessProgressUpdate>? progress = null,
        CancellationToken cancellationToken = default)
    {
        if (cancellationToken.IsCancellationRequested)
            return new ProcessExecutionResult(-1, string.Empty, "Cancelled.", false, true, false, TimeSpan.Zero);

        var recorded = Record(request, isAsync: true);
        foreach (var handler in _handlers)
        {
            var res = await handler(recorded, progress, cancellationToken).ConfigureAwait(false);
            if (res is not null) return res;
        }
        return DefaultResult;
    }

    public void ClearCommands()
    {
        lock (_lock) _commands.Clear();
    }

    private RecordedCommand Record(ProcessRunRequest request, bool isAsync)
    {
        var decoded = TryDecodePowerShell(request);
        var recorded = new RecordedCommand(request, decoded, isAsync);
        lock (_lock)
            _commands.Add(recorded);
        return recorded;
    }

    private static string TryDecodePowerShell(ProcessRunRequest request)
    {
        if (!request.FileName.Contains("powershell", StringComparison.OrdinalIgnoreCase))
            return string.Empty;

        var m = EncodedCommandRegex().Match(request.Arguments ?? string.Empty);
        if (!m.Success) return string.Empty;

        try
        {
            var bytes = Convert.FromBase64String(m.Groups[1].Value);
            return Encoding.Unicode.GetString(bytes);
        }
        catch
        {
            return string.Empty;
        }
    }

    [GeneratedRegex(@"-EncodedCommand\s+([A-Za-z0-9+/=]+)", RegexOptions.IgnoreCase)]
    private static partial Regex EncodedCommandRegex();
}
