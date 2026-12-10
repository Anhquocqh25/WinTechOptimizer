using System.Windows;
using WinTechOptimizer.Services;

namespace WinTechOptimizer.Views;

public partial class ChangelogWindow : Window
{
    public ChangelogWindow()
    {
        InitializeComponent();
        Title = $"WinTech Optimizer {VersionService.GetVersionDisplay()} - Changelog";
        TxtHeader.Text = $"WinTech Optimizer {VersionService.GetVersionDisplay()}";
        TxtVersionMeta.Text = $"Assembly / File Version: {VersionService.GetFileVersion()}";
        TxtMarkdown.Text = VersionService.GetChangelogMarkdown();
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
