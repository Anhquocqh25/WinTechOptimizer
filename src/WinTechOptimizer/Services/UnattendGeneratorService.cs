using System.IO;
using System.Security;
using System.Text;

namespace WinTechOptimizer.Services;

public sealed class UnattendOptions
{
    public bool BypassTpmAndRequirements { get; set; } = true;
    public bool BypassMicrosoftAccount { get; set; } = true;
    public bool DisableBitLockerAutoEncrypt { get; set; } = true;
    public bool CreateLocalUser { get; set; } = true;
    public string LocalUsername { get; set; } = "Admin";
    public string TimeZone { get; set; } = "SE Asia Standard Time";
    public bool AutoRunOptimizerOnFirstBoot { get; set; } = true;
}

public static class UnattendGeneratorService
{
    public static string GenerateXml(UnattendOptions opt)
    {
        var safeUser = SecurityElement.Escape(string.IsNullOrWhiteSpace(opt.LocalUsername) ? "Admin" : opt.LocalUsername.Trim());
        var safeTz = SecurityElement.Escape(opt.TimeZone);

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
            sb.AppendLine("            <Password><Value></Value><PlainText>true</PlainText></Password>");
            sb.AppendLine("          </LocalAccount>");
            sb.AppendLine("        </LocalAccounts>");
            sb.AppendLine("      </UserAccounts>");
            sb.AppendLine("      <AutoLogon>");
            sb.AppendLine($"        <Username>{safeUser}</Username>");
            sb.AppendLine("        <Enabled>true</Enabled>");
            sb.AppendLine("        <LogonCount>1</LogonCount>");
            sb.AppendLine("        <Password><Value></Value><PlainText>true</PlainText></Password>");
            sb.AppendLine("      </AutoLogon>");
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
        File.WriteAllText(path, GenerateXml(opt), new UTF8Encoding(false));
    }
}
