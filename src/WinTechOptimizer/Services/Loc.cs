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

    public string LangSwitch => IsVietnamese ? "EN" : "VI";

    public event PropertyChangedEventHandler? PropertyChanged;
}
