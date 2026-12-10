using System.IO;
using System.Xml.Linq;
using WinTechOptimizer.Models;
using WinTechOptimizer.Services;
using WinTechOptimizer.Tests.Fakes;
using Xunit;

namespace WinTechOptimizer.Tests;

[Collection("SerialSystemHelper")]
public sealed class R5_InstallerAndVersionTests
{
    [Fact]
    public async Task R5_15_InstallerService_ManifestLookupCaseInsensitive_WorkingDir_InteractiveFallback_AndCliSkip()
    {
        using var scope = new TestWorkspaceScope();
        var appsDir = Path.Combine(scope.Environment.AppBaseDirectory, "Apps");
        var subAppsDir = Path.Combine(appsDir, "Office");
        var netDriversDir = Path.Combine(scope.Environment.AppBaseDirectory, "Drivers", "Network");
        Directory.CreateDirectory(subAppsDir);
        Directory.CreateDirectory(netDriversDir);

        File.WriteAllText(Path.Combine(appsDir, "apps_manifest.json"), """
        {
          "7z-x64.exe": "/S",
          "Office/OfficeSetup.exe": { "silentArgs": "/configure configuration.xml", "interactive": false },
          "InteractiveTool.exe": { "silentArgs": "", "interactive": true },
          "NetDrv.exe": { "silentArgs": "/quiet /norestart", "interactive": false }
        }
        """);

        var sevenZipPath = Path.Combine(appsDir, "7Z-X64.EXE");
        var officePath = Path.Combine(subAppsDir, "officesetup.exe");
        var unknownAppPath = Path.Combine(appsDir, "UnknownSetup.exe");
        var interactiveAppPath = Path.Combine(appsDir, "InteractiveTool.exe");
        var knownDrvExePath = Path.Combine(netDriversDir, "netdrv.exe");
        var unknownDrvExePath = Path.Combine(netDriversDir, "UnknownDriver.exe");

        File.WriteAllText(sevenZipPath, "dummy");
        File.WriteAllText(officePath, "dummy");
        File.WriteAllText(unknownAppPath, "dummy");
        File.WriteAllText(interactiveAppPath, "dummy");
        File.WriteAllText(knownDrvExePath, "dummy");
        File.WriteAllText(unknownDrvExePath, "dummy");

        var installer = new InstallerService(scope.CommandRunner, scope.Environment);
        var scanned = installer.ScanLocal();

        var sevenZipItem = Assert.Single(scanned, i => i.LocalPath == sevenZipPath);
        Assert.True(sevenZipItem.HasKnownSilentArgs);
        Assert.Equal("/S", sevenZipItem.SilentArgs);

        var officeItem = Assert.Single(scanned, i => i.LocalPath == officePath);
        Assert.True(officeItem.HasKnownSilentArgs);
        Assert.Equal("/configure configuration.xml", officeItem.SilentArgs);

        var unknownItem = Assert.Single(scanned, i => i.LocalPath == unknownAppPath);
        Assert.False(unknownItem.HasKnownSilentArgs);
        Assert.Equal(string.Empty, unknownItem.SilentArgs);

        var interactiveItem = Assert.Single(scanned, i => i.LocalPath == interactiveAppPath);
        Assert.False(interactiveItem.HasKnownSilentArgs);

        var knownDrvItem = Assert.Single(scanned, i => i.LocalPath == knownDrvExePath);
        Assert.True(knownDrvItem.HasKnownSilentArgs);
        Assert.Equal("/quiet /norestart", knownDrvItem.SilentArgs);

        var unknownDrvItem = Assert.Single(scanned, i => i.LocalPath == unknownDrvExePath);
        Assert.False(unknownDrvItem.HasKnownSilentArgs);
        Assert.Equal(string.Empty, unknownDrvItem.SilentArgs);

        // Execute OfficeSetup -> custom args + WorkingDirectory + silent
        await installer.InstallItemInternalAsync(officeItem);
        var officeCmd = Assert.Single(scope.CommandRunner.Commands, c => c.Request.FileName == officePath);
        Assert.Equal("/configure configuration.xml", officeCmd.Request.Arguments);
        Assert.Equal(subAppsDir, officeCmd.Request.WorkingDirectory);
        Assert.False(officeCmd.Request.UseShellExecute);
        Assert.True(officeCmd.Request.CreateNoWindow);
        Assert.Null(officeCmd.Request.TimeoutMs);

        // Execute UnknownSetup interactively -> UseShellExecute=true, CreateNoWindow=false, no /S
        scope.CommandRunner.ClearCommands();
        await installer.InstallItemInternalAsync(unknownItem, unattendedCliMode: false);
        var unknownCmd = Assert.Single(scope.CommandRunner.Commands, c => c.Request.FileName == unknownAppPath);
        Assert.True(unknownCmd.Request.UseShellExecute);
        Assert.False(unknownCmd.Request.CreateNoWindow);
        Assert.Equal(string.Empty, unknownCmd.Request.Arguments);
        Assert.Equal(appsDir, unknownCmd.Request.WorkingDirectory);

        // Execute UnknownSetup in CLI unattended mode -> Skipped cleanly without launching
        scope.CommandRunner.ClearCommands();
        var cliSkipRes = await installer.InstallItemInternalAsync(unknownItem, unattendedCliMode: true);
        Assert.Equal(ExecutionStatus.Skipped, cliSkipRes.Status);
        Assert.Empty(scope.CommandRunner.Commands);

        // InstallOfflineNetworkDrivers uses manifest args for netdrv.exe and interactive for UnknownDriver.exe
        scope.CommandRunner.ClearCommands();
        var drvRes = await installer.InstallOfflineNetworkDriversInternalAsync(unattendedCliMode: false);
        Assert.Equal(ExecutionStatus.Success, drvRes.Status);
        var knownDrvCmd = Assert.Single(scope.CommandRunner.Commands, c => c.Request.FileName == knownDrvExePath);
        Assert.Equal("/quiet /norestart", knownDrvCmd.Request.Arguments);
        Assert.False(knownDrvCmd.Request.UseShellExecute);

        var unknownDrvCmd = Assert.Single(scope.CommandRunner.Commands, c => c.Request.FileName == unknownDrvExePath);
        Assert.Equal(string.Empty, unknownDrvCmd.Request.Arguments);
        Assert.True(unknownDrvCmd.Request.UseShellExecute);
        Assert.False(unknownDrvCmd.Request.CreateNoWindow);

        // In CLI mode, unknown driver exe is skipped
        scope.CommandRunner.ClearCommands();
        await installer.InstallOfflineNetworkDriversInternalAsync(unattendedCliMode: true);
        Assert.DoesNotContain(scope.CommandRunner.Commands, c => c.Request.FileName == unknownDrvExePath);
        Assert.Single(scope.CommandRunner.Commands, c => c.Request.FileName == knownDrvExePath);
    }

    [Fact]
    public void R5_16_VersionService_And_RepoMetadata_Match220_AndLoadEmbeddedChangelog()
    {
        Assert.Equal("2.2.0", VersionService.GetAppVersion());
        Assert.Equal("2.2.0.0", VersionService.GetFileVersion());
        Assert.Equal("v2.2.0", VersionService.GetVersionDisplay());
        Assert.Contains("v2.2.0", VersionService.GetWindowTitle());
        Assert.DoesNotContain("1.0.0", VersionService.GetAppVersion());

        var changelog = VersionService.GetChangelogMarkdown();
        Assert.DoesNotContain("Changelog resource not found", changelog);
        Assert.Contains("[v2.2.0]", changelog);
        Assert.Contains("[v2.1.0]", changelog);
        Assert.Contains("[v2.0.0]", changelog);
        Assert.Contains("[v1.0.0]", changelog);

        using var scope = new TestWorkspaceScope();
        var vm = scope.CreateViewModel();
        Assert.Equal("v2.2.0", vm.AppVersionDisplay);
        Assert.Contains("v2.2.0", vm.WindowTitle);

        // Verify repo metadata files (csproj, app.manifest, README.md) match 2.2.0
        var repoRoot = FindRepoRoot();
        Assert.NotNull(repoRoot);

        var csproj = File.ReadAllText(Path.Combine(repoRoot!, "src", "WinTechOptimizer", "WinTechOptimizer.csproj"));
        Assert.Contains("<Version>2.2.0</Version>", csproj);
        Assert.Contains("<AssemblyVersion>2.2.0.0</AssemblyVersion>", csproj);
        Assert.Contains("<FileVersion>2.2.0.0</FileVersion>", csproj);
        Assert.Contains("<InformationalVersion>2.2.0</InformationalVersion>", csproj);

        var manifestDoc = XDocument.Load(Path.Combine(repoRoot!, "src", "WinTechOptimizer", "app.manifest"));
        var identityVersion = manifestDoc.Root?
            .Element(XName.Get("assemblyIdentity", "urn:schemas-microsoft-com:asm.v1"))?
            .Attribute("version")?.Value;
        Assert.Equal("2.2.0.0", identityVersion);

        var readme = File.ReadAllText(Path.Combine(repoRoot!, "README.md"));
        Assert.Contains("v2.2.0", readme);
    }

    private static string? FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "WinTechOptimizer.sln")) &&
                File.Exists(Path.Combine(dir.FullName, "README.md")))
            {
                return dir.FullName;
            }
            dir = dir.Parent;
        }
        return null;
    }
}
