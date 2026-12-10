using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Security;
using System.Text;

namespace WinTechOptimizer.Services;

public sealed class UnattendOptions : INotifyPropertyChanged
{
    private bool _bypassTpmAndRequirements = true;
    private bool _bypassMicrosoftAccount = true;
    private bool _disableBitLockerAutoEncrypt = true;
    private bool _createLocalUser = true;
    private string _localUsername = "Admin";
    private string _localPassword = string.Empty;
    private bool _allowEmptyPassword = false;
    private bool _enableAutoLogon = false;
    private string _timeZone = "SE Asia Standard Time";
    private bool _autoRunOptimizerOnFirstBoot = true;

    public bool BypassTpmAndRequirements
    {
        get => _bypassTpmAndRequirements;
        set => SetField(ref _bypassTpmAndRequirements, value);
    }

    public bool BypassMicrosoftAccount
    {
        get => _bypassMicrosoftAccount;
        set => SetField(ref _bypassMicrosoftAccount, value);
    }

    public bool DisableBitLockerAutoEncrypt
    {
        get => _disableBitLockerAutoEncrypt;
        set => SetField(ref _disableBitLockerAutoEncrypt, value);
    }

    public bool CreateLocalUser
    {
        get => _createLocalUser;
        set => SetField(ref _createLocalUser, value);
    }

    public string LocalUsername
    {
        get => _localUsername;
        set => SetField(ref _localUsername, value);
    }

    public string LocalPassword
    {
        get => _localPassword;
        set => SetField(ref _localPassword, value);
    }

    public bool AllowEmptyPassword
    {
        get => _allowEmptyPassword;
        set => SetField(ref _allowEmptyPassword, value);
    }

    public bool EnableAutoLogon
    {
        get => _enableAutoLogon;
        set => SetField(ref _enableAutoLogon, value);
    }

    public string TimeZone
    {
        get => _timeZone;
        set => SetField(ref _timeZone, value);
    }

    public bool AutoRunOptimizerOnFirstBoot
    {
        get => _autoRunOptimizerOnFirstBoot;
        set => SetField(ref _autoRunOptimizerOnFirstBoot, value);
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private bool SetField<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
            return false;

        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        return true;
    }
}

public static class UnattendGeneratorService
{
    public static (bool IsValid, string ErrorMessage) ValidateOptions(UnattendOptions opt)
    {
        ArgumentNullException.ThrowIfNull(opt);

        if (opt.EnableAutoLogon && !opt.CreateLocalUser)
        {
            return (false, Loc.Instance.IsVietnamese
                ? "Tùy chọn AutoLogon yêu cầu bật 'Tạo tài khoản Local'."
                : "EnableAutoLogon requires 'CreateLocalUser' to be enabled.");
        }

        if (opt.CreateLocalUser)
        {
            if (string.IsNullOrWhiteSpace(opt.LocalUsername))
            {
                return (false, Loc.Instance.IsVietnamese
                    ? "Tên tài khoản Local không được để trống."
                    : "Local username cannot be empty.");
            }

            if (string.IsNullOrEmpty(opt.LocalPassword) && !opt.AllowEmptyPassword)
            {
                return (false, Loc.Instance.IsVietnamese
                    ? "Vui lòng nhập mật khẩu cho tài khoản Local hoặc bật tùy chọn 'Cho phép mật khẩu trống'."
                    : "Please enter a password for the local user or explicitly enable 'Allow empty password'.");
            }
        }

        return (true, string.Empty);
    }

    public static string GenerateXml(UnattendOptions opt)
    {
        ArgumentNullException.ThrowIfNull(opt);

        var safeUser = SecurityElement.Escape(string.IsNullOrWhiteSpace(opt.LocalUsername) ? "Admin" : opt.LocalUsername.Trim());
        var rawPassword = opt.AllowEmptyPassword && string.IsNullOrEmpty(opt.LocalPassword)
            ? string.Empty
            : (opt.LocalPassword ?? string.Empty);
        var safePassword = SecurityElement.Escape(rawPassword);
        var safeTz = SecurityElement.Escape(string.IsNullOrWhiteSpace(opt.TimeZone) ? "SE Asia Standard Time" : opt.TimeZone.Trim());

        var winPeCmds = new List<string>();
        if (opt.BypassTpmAndRequirements)
        {
            winPeCmds.Add("reg add HKLM\\SYSTEM\\Setup\\LabConfig /v BypassTPMCheck /t REG_DWORD /d 1 /f");
            winPeCmds.Add("reg add HKLM\\SYSTEM\\Setup\\LabConfig /v BypassSecureBootCheck /t REG_DWORD /d 1 /f");
            winPeCmds.Add("reg add HKLM\\SYSTEM\\Setup\\LabConfig /v BypassRAMCheck /t REG_DWORD /d 1 /f");
            winPeCmds.Add("reg add HKLM\\SYSTEM\\Setup\\LabConfig /v BypassCPUCheck /t REG_DWORD /d 1 /f");
            winPeCmds.Add("reg add HKLM\\SYSTEM\\Setup\\LabConfig /v BypassStorageCheck /t REG_DWORD /d 1 /f");
        }

        var specializeCmds = new List<string>();
        if (opt.BypassMicrosoftAccount)
            specializeCmds.Add("reg add HKLM\\SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\OOBE /v BypassNRO /t REG_DWORD /d 1 /f");
        if (opt.DisableBitLockerAutoEncrypt)
            specializeCmds.Add("reg add HKLM\\SYSTEM\\CurrentControlSet\\Control\\BitLocker /v PreventDeviceEncryption /t REG_DWORD /d 1 /f");

        var sb = new StringBuilder();
        sb.AppendLine("<?xml version=\"1.0\" encoding=\"utf-8\"?>");
        sb.AppendLine("<unattend xmlns=\"urn:schemas-microsoft-com:unattend\">");

        // windowsPE pass
        if (winPeCmds.Count > 0)
        {
            sb.AppendLine("  <settings pass=\"windowsPE\">");
            sb.AppendLine("    <component name=\"Microsoft-Windows-Setup\" processorArchitecture=\"amd64\" publicKeyToken=\"31bf3856ad364e35\" language=\"neutral\" versionScope=\"nonSxS\">");
            sb.AppendLine("      <RunSynchronous>");
            for (int i = 0; i < winPeCmds.Count; i++)
            {
                sb.AppendLine($"        <RunSynchronousCommand wcm:action=\"add\" xmlns:wcm=\"http://schemas.microsoft.com/WMIConfig/2002/State\">");
                sb.AppendLine($"          <Order>{i + 1}</Order>");
                sb.AppendLine($"          <Path>{SecurityElement.Escape(winPeCmds[i])}</Path>");
                sb.AppendLine("        </RunSynchronousCommand>");
            }
            sb.AppendLine("      </RunSynchronous>");
            sb.AppendLine("    </component>");
            sb.AppendLine("  </settings>");
        }

        // specialize pass
        if (specializeCmds.Count > 0)
        {
            sb.AppendLine("  <settings pass=\"specialize\">");
            sb.AppendLine("    <component name=\"Microsoft-Windows-Deployment\" processorArchitecture=\"amd64\" publicKeyToken=\"31bf3856ad364e35\" language=\"neutral\" versionScope=\"nonSxS\">");
            sb.AppendLine("      <RunSynchronous>");
            for (int i = 0; i < specializeCmds.Count; i++)
            {
                sb.AppendLine($"        <RunSynchronousCommand wcm:action=\"add\" xmlns:wcm=\"http://schemas.microsoft.com/WMIConfig/2002/State\">");
                sb.AppendLine($"          <Order>{i + 1}</Order>");
                sb.AppendLine($"          <Path>{SecurityElement.Escape(specializeCmds[i])}</Path>");
                sb.AppendLine("        </RunSynchronousCommand>");
            }
            sb.AppendLine("      </RunSynchronous>");
            sb.AppendLine("    </component>");
            sb.AppendLine("  </settings>");
        }

        // oobeSystem pass
        sb.AppendLine("  <settings pass=\"oobeSystem\">");
        sb.AppendLine("    <component name=\"Microsoft-Windows-Shell-Setup\" processorArchitecture=\"amd64\" publicKeyToken=\"31bf3856ad364e35\" language=\"neutral\" versionScope=\"nonSxS\">");
        sb.AppendLine($"      <TimeZone>{safeTz}</TimeZone>");
        sb.AppendLine("      <OOBE>");
        sb.AppendLine("        <HideEULAPage>true</HideEULAPage>");
        sb.AppendLine("        <HideOEMRegistrationScreen>true</HideOEMRegistrationScreen>");
        sb.AppendLine("        <HideOnlineAccountScreens>true</HideOnlineAccountScreens>");
        sb.AppendLine("        <HideWirelessSetupInOOBE>false</HideWirelessSetupInOOBE>");
        sb.AppendLine("        <ProtectYourPC>3</ProtectYourPC>");
        sb.AppendLine("      </OOBE>");

        if (opt.CreateLocalUser)
        {
            sb.AppendLine("      <UserAccounts>");
            sb.AppendLine("        <LocalAccounts>");
            sb.AppendLine("          <LocalAccount wcm:action=\"add\" xmlns:wcm=\"http://schemas.microsoft.com/WMIConfig/2002/State\">");
            sb.AppendLine($"            <Name>{safeUser}</Name>");
            sb.AppendLine("            <Group>Administrators</Group>");
            sb.AppendLine($"            <Password><Value>{safePassword}</Value><PlainText>true</PlainText></Password>");
            sb.AppendLine("          </LocalAccount>");
            sb.AppendLine("        </LocalAccounts>");
            sb.AppendLine("      </UserAccounts>");

            if (opt.EnableAutoLogon)
            {
                sb.AppendLine("      <AutoLogon>");
                sb.AppendLine($"        <Username>{safeUser}</Username>");
                sb.AppendLine("        <Enabled>true</Enabled>");
                sb.AppendLine("        <LogonCount>1</LogonCount>");
                sb.AppendLine($"        <Password><Value>{safePassword}</Value><PlainText>true</PlainText></Password>");
                sb.AppendLine("      </AutoLogon>");
            }
        }

        if (opt.AutoRunOptimizerOnFirstBoot)
        {
            sb.AppendLine("      <FirstLogonCommands>");
            sb.AppendLine("        <SynchronousCommand wcm:action=\"add\" xmlns:wcm=\"http://schemas.microsoft.com/WMIConfig/2002/State\">");
            sb.AppendLine("          <Order>1</Order>");
            sb.AppendLine("          <CommandLine>cmd /c for %d in (D E F G H I J K) do if exist %d:\\WinTechOptimizer\\WinTechOptimizer.exe start \"\" \"%d:\\WinTechOptimizer\\WinTechOptimizer.exe\"</CommandLine>");
            sb.AppendLine("          <Description>Launch WinTech Optimizer from USB</Description>");
            sb.AppendLine("        </SynchronousCommand>");
            sb.AppendLine("      </FirstLogonCommands>");
        }

        sb.AppendLine("    </component>");
        sb.AppendLine("  </settings>");
        sb.AppendLine("</unattend>");

        return sb.ToString();
    }

    public static void SaveToFile(string path, UnattendOptions opt)
    {
        var (isValid, error) = ValidateOptions(opt);
        if (!isValid)
            throw new InvalidOperationException(error);

        File.WriteAllText(path, GenerateXml(opt), new UTF8Encoding(false));
    }
}
