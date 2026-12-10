using System.ComponentModel;

namespace WinTechOptimizer.Services;

public sealed class Loc : INotifyPropertyChanged
{
    public static Loc Instance { get; } = new();

    private bool _isVietnamese = true;
    public bool IsVietnamese
    {
        get => _isVietnamese;
        set
        {
            if (_isVietnamese == value) return;
            _isVietnamese = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));
        }
    }

    public string T(string vi, string en) => IsVietnamese ? vi : en;

    public string AppSubtitle => T("Công cụ tối ưu Windows & Cài đặt Portable", "Portable Windows Optimizer & Installer");
    public string GroupOverview => T("TỔNG QUAN", "OVERVIEW");
    public string GroupOptimize => T("TỐI ƯU HÓA", "OPTIMIZATION");
    public string GroupManage => T("QUẢN LÝ", "MANAGEMENT");
    public string GroupSystem => T("HỆ THỐNG", "SYSTEM");

    public string NavDashboard => T("Tổng quan & Sức khỏe", "Dashboard & Health");
    public string NavTweaks => T("Tinh chỉnh (55+)", "Tweaks (55+)");
    public string NavAppx => T("Gỡ Bloatware (AppX)", "AppX Debloater");
    public string NavStartup => T("Startup Manager", "Startup Manager");
    public string NavTasks => T("Scheduled Tasks", "Scheduled Tasks");
    public string NavServices => T("Windows Services", "Windows Services");
    public string NavInstaller => T("Cài App & Driver", "App & Driver Installer");
    public string NavCleanup => T("Dọn dẹp & Giảm dung lượng", "Disk Cleanup & Shrink");
    public string NavUnattend => T("Tạo autounattend.xml", "Unattend Generator");
    public string NavTools => T("Tiện ích & DNS", "Tech Tools & DNS");

    public string BtnApplySelected => T("Backup & Áp dụng mục đã chọn", "Backup & Apply Selected");
    public string BtnRevertSelected => T("Hoàn tác mục đã chọn", "Revert Selected");
    public string BtnAutoSetup => T("Chạy Auto-Setup (Chuẩn KTV)", "Run 1-Click Auto-Setup");
    public string BtnRunCleanup => T("Bắt đầu Dọn dẹp & Giải phóng", "Start Cleanup & Shrink");
    public string BtnScanJunk => T("Quét dung lượng rác", "Scan Junk Size");
    public string BtnInstallSelected => T("Cài đặt mục đã chọn (Silent)", "Install Selected (Silent)");
    public string BtnGenerateUnattend => T("Xuất file autounattend.xml", "Export autounattend.xml");

    public string CatAll => T("Tất cả (55)", "All (55)");
    public string PresetLabel => T("Cấu hình mẫu:", "Preset:");
    public string PresetOffice => T("Văn phòng / An toàn", "Office / Safe");
    public string PresetGaming => T("Gaming / Hiệu năng", "Gaming / Performance");
    public string PresetMax => T("Tối đa / Siêu nhẹ", "Maximum / Lite");
    public string PresetClear => T("Bỏ chọn hết", "Clear All");

    public string CustomPresetLabel => T("Preset tùy chỉnh:", "Custom Preset:");
    public string BtnSavePreset => T("Lưu mới", "Save New");
    public string BtnUpdatePreset => T("Cập nhật", "Update");
    public string BtnDeletePreset => T("Xóa", "Delete");

    public string AppxScopeLabel => T("Phạm vi gỡ AppX:", "Removal Scope:");
    public string AppxScopeCurrentUser => T("Chỉ User hiện tại (An toàn)", "Current User Only (Safe)");
    public string AppxScopeAllUsers => T("Tất cả Users & Provisioned", "All Users & Provisioned");

    public string DnsAdaptersTitle => T("Chọn Card mạng để áp dụng DNS:", "Select Network Adapters for DNS:");
    public string BtnRefreshAdapters => T("Làm mới Card mạng", "Refresh Adapters");
    public string BtnRestoreDns => T("Hoàn tác DNS gốc", "Restore Original DNS");

    public string UnattendCreateUserLabel => T("Tạo tài khoản Local Admin", "Create Local Admin Account");
    public string UnattendPasswordLabel => T("Mật khẩu Local (để trống nếu chọn cho phép trống):", "Local Password:");
    public string UnattendAllowEmptyPwdLabel => T("Cho phép mật khẩu trống (AllowEmptyPassword)", "Allow empty password");
    public string UnattendAutoLogonLabel => T("Tự động đăng nhập 1 lần khi vào Win (AutoLogon)", "Enable AutoLogon (requires Local Account)");
    public string UnattendBitLockerLabel => T("Tắt tự động mã hóa BitLocker Device Encryption", "Disable BitLocker Auto-Encryption");

    public string BadgeSync => T("Sync", "Sync");
    public string BadgeSearch => T("Search", "Search");
    public string BadgeInUse => T("Đang chạy", "In Use");
    public string ChangelogButton => T("Nhật ký phiên bản", "Changelog");

    public string LangSwitch => IsVietnamese ? "EN" : "VI";

    public event PropertyChangedEventHandler? PropertyChanged;
}
