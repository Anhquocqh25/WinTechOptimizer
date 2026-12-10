using WinTechOptimizer.Models;
using WinTechOptimizer.Services;

namespace WinTechOptimizer.Tests.Fakes;

public sealed class FakeDialogService : IDialogService
{
    public bool ConfirmResult { get; set; } = true;
    public bool ConfirmCleanupScopeResult { get; set; } = true;
    public AutoSetupConfigResult? AutoSetupResult { get; set; }
    public string? SaveFileDialogResult { get; set; }
    public string? OpenFileDialogResult { get; set; }

    public List<(string Title, string Message, bool IsWarning)> ConfirmCalls { get; } = [];
    public List<(string Title, string Message, bool IsWarning)> InfoCalls { get; } = [];
    public List<AutoSetupConfigContext> AutoSetupContexts { get; } = [];
    public List<CleanupScopePreview> CleanupPreviews { get; } = [];

    public bool Confirm(string title, string message, bool isWarning = true)
    {
        ConfirmCalls.Add((title, message, isWarning));
        return ConfirmResult;
    }

    public void ShowInfo(string title, string message, bool isWarning = false)
    {
        InfoCalls.Add((title, message, isWarning));
    }

    public AutoSetupConfigResult? ShowAutoSetupDialog(AutoSetupConfigContext context)
    {
        AutoSetupContexts.Add(context);
        return AutoSetupResult;
    }

    public bool ConfirmCleanupScope(CleanupScopePreview preview)
    {
        CleanupPreviews.Add(preview);
        return ConfirmCleanupScopeResult;
    }

    public string? ShowSaveFileDialog(string filter, string defaultFileName) => SaveFileDialogResult;
    public string? ShowOpenFileDialog(string filter) => OpenFileDialogResult;
}

public sealed class DirectDispatcher : IAppDispatcher
{
    public void Invoke(Action action) => action();
}
