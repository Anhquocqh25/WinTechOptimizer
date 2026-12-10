using System.Windows;
using WinTechOptimizer.Services;

namespace WinTechOptimizer.Views;

public partial class PresetEditorDialog : Window
{
    public string PresetName => TxtName.Text.Trim();

    public PresetEditorDialog(string initialName, int selectedCount)
    {
        InitializeComponent();
        bool isVi = Loc.Instance.IsVietnamese;
        Title = isVi ? "Lưu Preset Tùy Chỉnh" : "Save Custom Preset";
        TxtPrompt.Text = isVi ? "Tên Preset:" : "Preset Name:";
        TxtHint.Text = isVi
            ? $"Sẽ lưu {selectedCount} tinh chỉnh đang được đánh dấu chọn."
            : $"Will save {selectedCount} currently selected tweaks.";
        TxtName.Text = initialName;
        TxtName.SelectAll();
        TxtName.Focus();
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(TxtName.Text))
        {
            MessageBox.Show(
                Loc.Instance.T("Tên Preset không được để trống.", "Preset name cannot be empty."),
                "WinTech Optimizer",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return;
        }
        DialogResult = true;
        Close();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
