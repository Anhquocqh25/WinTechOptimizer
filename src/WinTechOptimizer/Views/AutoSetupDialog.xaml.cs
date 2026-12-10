using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using WinTechOptimizer.Models;
using WinTechOptimizer.Services;

namespace WinTechOptimizer.Views;

public partial class AutoSetupDialog : Window
{
    public sealed class AdapterSelectionRow
    {
        public int InterfaceIndex { get; init; }
        public string DisplayLabel { get; init; } = string.Empty;
        public bool IsSelected { get; set; }
    }

    private readonly AutoSetupConfigContext _context;
    private readonly ObservableCollection<AdapterSelectionRow> _adapters = [];

    public AutoSetupConfigResult? Result { get; private set; }

    public AutoSetupDialog(AutoSetupConfigContext context)
    {
        _context = context;
        InitializeComponent();

        var isVi = Loc.Instance.IsVietnamese;
        Title = isVi ? "Cấu hình Auto-Setup" : "Auto-Setup Configuration";
        TxtTitle.Text = isVi
            ? $"Chuẩn bị Auto-Setup: {context.Preset}"
            : $"Auto-Setup Configuration: {context.Preset}";

        TxtSummary.Text = isVi
            ? $"Đã chọn {context.SelectedTweaks.Count} tinh chỉnh trên ổ hệ điều hành {context.SystemDriveLetter}:\\. Hãy kiểm tra phạm vi DNS, AppX và dọn rác trước khi thực thi."
            : $"Selected {context.SelectedTweaks.Count} tweaks on OS drive {context.SystemDriveLetter}:\\. Review DNS, AppX, and cleanup scope before running.";

        if (context.HasHighImpactTweaks)
        {
            WarningBanner.Visibility = Visibility.Visible;
            TxtWarning.Text = isVi
                ? "Preset này có tinh chỉnh mức Moderate/Advanced. Hệ thống sẽ tạo bản Backup 5 miền trước khi áp dụng."
                : "This preset includes Moderate/Advanced tweaks. A 5-domain pre-change backup will be captured first.";
        }

        foreach (var adapter in context.AvailableAdapters)
        {
            var dns = adapter.CurrentDnsServers.Length > 0
                ? string.Join(", ", adapter.CurrentDnsServers)
                : "DHCP";
            var virtTag = adapter.IsVirtual ? " [Virtual]" : string.Empty;
            bool defaultSelect = string.Equals(adapter.Status, "Up", StringComparison.OrdinalIgnoreCase) && !adapter.IsVirtual;

            _adapters.Add(new AdapterSelectionRow
            {
                InterfaceIndex = adapter.InterfaceIndex,
                DisplayLabel = $"{adapter.Name}{virtTag} ({adapter.Status}) — DNS: {dns}",
                IsSelected = defaultSelect
            });
        }

        AdapterList.ItemsSource = _adapters;
        if (_adapters.Count == 0)
            ChkApplyDns.IsChecked = false;
    }

    private void DnsToggle_Changed(object sender, RoutedEventArgs e)
    {
        if (DnsOptionsPanel is not null)
            DnsOptionsPanel.IsEnabled = ChkApplyDns.IsChecked == true;
    }

    private void CleanupToggle_Changed(object sender, RoutedEventArgs e)
    {
        if (CleanupOptionsPanel is not null)
            CleanupOptionsPanel.IsEnabled = ChkRunCleanup.IsChecked == true;
    }

    private void Confirm_Click(object sender, RoutedEventArgs e)
    {
        bool applyDns = ChkApplyDns.IsChecked == true;
        string dnsTag = CmbDnsPreset.SelectedItem is ComboBoxItem item && item.Tag is string tag ? tag : "CF";
        var selectedIndices = applyDns
            ? _adapters.Where(a => a.IsSelected).Select(a => a.InterfaceIndex).ToList()
            : [];

        var scope = RadAllUsers.IsChecked == true
            ? AppxRemovalScope.AllUsersAndProvisioned
            : AppxRemovalScope.CurrentUserOnly;

        bool runCleanup = ChkRunCleanup.IsChecked == true;
        bool includeWinOld = runCleanup && ChkWindowsOld.IsChecked == true;
        bool includeResetBase = runCleanup && ChkResetBase.IsChecked == true;

        Result = new AutoSetupConfigResult(
            Confirmed: true,
            ApplyDns: applyDns && selectedIndices.Count > 0,
            DnsPresetTag: applyDns ? dnsTag : string.Empty,
            SelectedAdapterIndices: selectedIndices,
            AppxScope: scope,
            RunCleanup: runCleanup,
            IncludeWindowsOld: includeWinOld,
            IncludeResetBase: includeResetBase);

        DialogResult = true;
        Close();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        Result = null;
        DialogResult = false;
        Close();
    }
}
