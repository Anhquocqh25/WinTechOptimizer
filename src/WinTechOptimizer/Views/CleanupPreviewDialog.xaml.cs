using System.Windows;
using WinTechOptimizer.Models;
using WinTechOptimizer.Services;

namespace WinTechOptimizer.Views;

public partial class CleanupPreviewDialog : Window
{
    private sealed record TargetRow(string Title, string PathsDisplay, string SizeDisplay);

    public CleanupPreviewDialog(CleanupScopePreview preview)
    {
        InitializeComponent();

        bool isVi = Loc.Instance.IsVietnamese;
        Title = isVi ? "Xác nhận phạm vi dọn dẹp" : "Confirm Cleanup Scope";
        TxtTitle.Text = isVi
            ? $"Xem trước phạm vi dọn dẹp (Ổ {preview.SystemDriveLetter}:\\)"
            : $"Cleanup Scope Preview (Drive {preview.SystemDriveLetter}:\\)";

        TxtDriveInfo.Text = isVi
            ? $"Ước lượng dung lượng mục tiêu: ~{preview.TotalEstimatedMb:0.1} MB | ResetBase: {(preview.IncludeResetBase ? "Có" : "Không")} | CompactOS: {(preview.IncludeCompactOs ? "Có" : "Không")}"
            : $"Estimated target size: ~{preview.TotalEstimatedMb:0.1} MB | ResetBase: {(preview.IncludeResetBase ? "Yes" : "No")} | CompactOS: {(preview.IncludeCompactOs ? "Yes" : "No")}";

        if (preview.Warnings.Count > 0)
        {
            WarningsCard.Visibility = Visibility.Visible;
            WarningsList.ItemsSource = preview.Warnings;
        }

        TargetsList.ItemsSource = preview.Targets
            .Select(t => new TargetRow(
                t.IsDestructive ? $"[!] {t.Title}" : t.Title,
                string.Join(" | ", t.ResolvedPaths),
                t.EstimatedMb >= 1024 ? $"{Math.Round(t.EstimatedMb / 1024.0, 2)} GB" : $"{t.EstimatedMb:0.1} MB"))
            .ToList();
    }

    private void Confirm_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = true;
        Close();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
