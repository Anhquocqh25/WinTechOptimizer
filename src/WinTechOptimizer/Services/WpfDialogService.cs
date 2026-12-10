using System.Windows;
using Microsoft.Win32;
using WinTechOptimizer.Models;
using WinTechOptimizer.Views;

namespace WinTechOptimizer.Services;

public sealed class WpfDialogService : IDialogService
{
    public bool Confirm(string title, string message, bool isWarning = true)
    {
        var result = MessageBox.Show(
            message,
            title,
            MessageBoxButton.YesNo,
            isWarning ? MessageBoxImage.Warning : MessageBoxImage.Question);
        return result == MessageBoxResult.Yes;
    }

    public void ShowInfo(string title, string message, bool isWarning = false)
    {
        MessageBox.Show(
            message,
            title,
            MessageBoxButton.OK,
            isWarning ? MessageBoxImage.Warning : MessageBoxImage.Information);
    }

    public AutoSetupConfigResult? ShowAutoSetupDialog(AutoSetupConfigContext context)
    {
        var dlg = new AutoSetupDialog(context)
        {
            Owner = GetActiveMainWindow()
        };
        return dlg.ShowDialog() == true ? dlg.Result : null;
    }

    public bool ConfirmCleanupScope(CleanupScopePreview preview)
    {
        var dlg = new CleanupPreviewDialog(preview)
        {
            Owner = GetActiveMainWindow()
        };
        return dlg.ShowDialog() == true;
    }

    public string? ShowSaveFileDialog(string filter, string defaultFileName)
    {
        var dlg = new SaveFileDialog
        {
            Filter = filter,
            FileName = defaultFileName
        };
        return dlg.ShowDialog() == true ? dlg.FileName : null;
    }

    public string? ShowOpenFileDialog(string filter)
    {
        var dlg = new OpenFileDialog
        {
            Filter = filter
        };
        return dlg.ShowDialog() == true ? dlg.FileName : null;
    }

    private static Window? GetActiveMainWindow()
    {
        var main = Application.Current?.MainWindow;
        return main is { IsVisible: true } ? main : null;
    }
}

public sealed class WpfDispatcher : IAppDispatcher
{
    public void Invoke(Action action)
    {
        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is null || dispatcher.CheckAccess())
        {
            action();
        }
        else
        {
            dispatcher.Invoke(action);
        }
    }
}
