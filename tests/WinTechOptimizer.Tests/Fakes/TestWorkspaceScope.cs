using System.IO;
using WinTechOptimizer.Services;
using WinTechOptimizer.ViewModels;
using Xunit;

namespace WinTechOptimizer.Tests.Fakes;

[CollectionDefinition("SerialSystemHelper", DisableParallelization = true)]
public sealed class SerialSystemHelperCollectionDefinition
{
}

public sealed class TestWorkspaceScope : IDisposable
{
    public string TempRoot { get; }
    public InMemoryRegistryAccessor Registry { get; }
    public FakeCommandRunner CommandRunner { get; }
    public FakeSystemEnvironment Environment { get; }
    public FakeDialogService Dialogs { get; }
    public DirectDispatcher Dispatcher { get; }
    public BackupService BackupService { get; }
    public string BackupsRoot { get; }
    public string CustomPresetsPath { get; }

    public TestWorkspaceScope()
    {
        TempRoot = Path.Combine(Path.GetTempPath(), "WinTechOptimizer_Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(TempRoot);

        BackupsRoot = Path.Combine(TempRoot, "Backups");
        CustomPresetsPath = Path.Combine(TempRoot, "Presets", "custom_presets.json");

        Registry = new InMemoryRegistryAccessor();
        CommandRunner = new FakeCommandRunner();
        Environment = new FakeSystemEnvironment(TempRoot);
        Dialogs = new FakeDialogService();
        Dispatcher = new DirectDispatcher();
        BackupService = new BackupService(Registry, CommandRunner, Environment, BackupsRoot);

        SystemCommandHelper.Registry = Registry;
        SystemCommandHelper.CommandRunner = CommandRunner;
        SystemCommandHelper.Environment = Environment;
        SystemCommandHelper.Backup = BackupService;
        Loc.Instance.IsVietnamese = true;
    }

    public MainViewModel CreateViewModel(bool autoLoadData = false, IBackupService? backupOverride = null)
    {
        return new MainViewModel(
            registry: Registry,
            commandRunner: CommandRunner,
            environment: Environment,
            backupService: backupOverride ?? BackupService,
            dialogService: Dialogs,
            dispatcher: Dispatcher,
            customPresetsPath: CustomPresetsPath,
            autoLoadData: autoLoadData);
    }

    public void Dispose()
    {
        SystemCommandHelper.ResetDefaults();
        Loc.Instance.IsVietnamese = true;

        try
        {
            if (Directory.Exists(TempRoot))
                Directory.Delete(TempRoot, recursive: true);
        }
        catch
        {
            // Best-effort cleanup of temp dir
        }
    }
}
