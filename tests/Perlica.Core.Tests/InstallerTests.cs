using System.IO.Abstractions.TestingHelpers;
using Perlica.Core;

namespace Perlica.Core.Tests;

public class InstallerTests
{
    private const string Game = @"C:\Games\Starfall\Bin";
    private const string V1 = @"C:\cache\v0.9.4\files";
    private const string V2 = @"C:\cache\v0.9.5\files";

    private static readonly ReleaseInfo R1 = Release("v0.9.4");
    private static readonly ReleaseInfo R2 = Release("v0.9.5");

    private static ReleaseInfo Release(string tag, Channel ch = Channel.Stable) =>
        new(tag, ch, DateTimeOffset.UnixEpoch, "o.7z", "https://x/o.7z", 1, null, "", "");

    private static MockFileSystem NewFs()
    {
        var fs = new MockFileSystem();
        fs.AddFile($@"{Game}\Starfall.exe", new MockFileData("game exe"));
        fs.AddFile($@"{Game}\data.pak", new MockFileData("data"));

        // v1 is wrapped in a top folder, like many archives are
        fs.AddFile($@"{V1}\OptiScaler_0.9.4\OptiScaler.dll", new MockFileData("dll v1"));
        fs.AddFile($@"{V1}\OptiScaler_0.9.4\OptiScaler.ini", new MockFileData("[Upscalers]\nDx12Upscaler=auto\n[Spoofing]\nDxgi=auto\nOldKey=1\n"));
        fs.AddFile($@"{V1}\OptiScaler_0.9.4\OptiScaler Setup.bat", new MockFileData("@echo off"));
        fs.AddFile($@"{V1}\OptiScaler_0.9.4\D3D12_Optiscaler\D3D12Core.dll", new MockFileData("core v1"));

        fs.AddFile($@"{V2}\OptiScaler.dll", new MockFileData("dll v2"));
        fs.AddFile($@"{V2}\!! EXTRACT ALL FILES TO GAME FOLDER !!", new MockFileData(""));
        fs.AddFile($@"{V2}\OptiScaler\Streamlined_fetcher_windows.bat", new MockFileData("@echo off"));
        fs.AddFile($@"{V2}\OptiScaler.ini", new MockFileData("; new comment\n[Upscalers]\nDx12Upscaler=auto\n[Spoofing]\nDxgi=auto\nNewKey=0\n"));
        fs.AddFile($@"{V2}\OptiScaler\fakenvapi.dll", new MockFileData("nvapi v2"));
        return fs;
    }

    private static Dictionary<string, string> Snapshot(MockFileSystem fs) =>
        fs.AllFiles.Where(f => f.StartsWith(Game, StringComparison.OrdinalIgnoreCase))
            .ToDictionary(f => f, f => fs.File.ReadAllText(f), StringComparer.OrdinalIgnoreCase);

    [Fact]
    public void Install_renames_dll_skips_scripts_and_writes_manifest()
    {
        var fs = NewFs();
        var result = new Installer(fs).Install(Game, R1, V1, "dxgi.dll");

        Assert.Equal("dll v1", fs.File.ReadAllText($@"{Game}\dxgi.dll"));
        Assert.False(fs.File.Exists($@"{Game}\OptiScaler.dll"));
        Assert.False(fs.File.Exists($@"{Game}\OptiScaler Setup.bat"));
        Assert.True(fs.File.Exists($@"{Game}\D3D12_Optiscaler\D3D12Core.dll"));
        Assert.Equal(3, result.FilesAdded);

        var manifest = new ManifestStore(fs).Load(Game)!;
        Assert.Equal("v0.9.4", manifest.Tag);
        Assert.Contains(manifest.Files, f => f.Path == "dxgi.dll" && f.SourcePath == "OptiScaler.dll");
        Assert.Contains("D3D12_Optiscaler", manifest.Directories);
        Assert.DoesNotContain(fs.AllDirectories, d => d.Contains(".perlica-tx-"));
    }

    [Fact]
    public void Uninstall_restores_folder_byte_for_byte()
    {
        var fs = NewFs();
        var before = Snapshot(fs);
        var installer = new Installer(fs);

        installer.Install(Game, R1, V1, "dxgi.dll");
        installer.Uninstall(Game);

        Assert.Equal(before, Snapshot(fs));
        Assert.False(fs.Directory.Exists($@"{Game}\.perlica"));
        Assert.False(fs.Directory.Exists($@"{Game}\D3D12_Optiscaler"));
    }

    [Fact]
    public void Conflict_fails_without_changing_anything()
    {
        var fs = NewFs();
        fs.AddFile($@"{Game}\dxgi.dll", new MockFileData("reshade"));
        var before = Snapshot(fs);

        var ex = Assert.Throws<ConflictException>(() => new Installer(fs).Install(Game, R1, V1, "dxgi.dll"));

        Assert.Equal(["dxgi.dll"], ex.Paths);
        Assert.Equal(before, Snapshot(fs));
    }

    [Fact]
    public void Conflict_backup_is_restored_on_uninstall()
    {
        var fs = NewFs();
        fs.AddFile($@"{Game}\dxgi.dll", new MockFileData("reshade"));
        var before = Snapshot(fs);
        var installer = new Installer(fs);

        var result = installer.Install(Game, R1, V1, "dxgi.dll", ConflictResolution.BackupAndReplace);
        Assert.Equal(1, result.FilesBackedUp);
        Assert.Equal("dll v1", fs.File.ReadAllText($@"{Game}\dxgi.dll"));

        installer.Uninstall(Game);
        Assert.Equal(before, Snapshot(fs));
    }

    [Fact]
    public void Switch_carries_user_ini_edits_and_reports_dropped_keys()
    {
        var fs = NewFs();
        fs.AddFile($@"{Game}\dxgi.dll", new MockFileData("reshade"));
        var installer = new Installer(fs);
        installer.Install(Game, R1, V1, "dxgi.dll", ConflictResolution.BackupAndReplace);
        fs.File.WriteAllText($@"{Game}\OptiScaler.ini", "[Upscalers]\nDx12Upscaler=xess\n[Spoofing]\nDxgi=false\nOldKey=7\n");

        var result = installer.Switch(Game, R2, V2);

        var ini = IniMerger.Parse(fs.File.ReadAllText($@"{Game}\OptiScaler.ini"));
        Assert.Equal("xess", ini[new IniKey("Upscalers", "Dx12Upscaler")]);
        Assert.Equal("false", ini[new IniKey("Spoofing", "Dxgi")]);
        Assert.Equal("0", ini[new IniKey("Spoofing", "NewKey")]);
        Assert.Equal(2, result.IniReport!.Kept.Count);
        Assert.Equal("OldKey", Assert.Single(result.IniReport.Dropped).Key.Key);

        // old-only files gone, new ones present, original dxgi still backed up
        Assert.False(fs.Directory.Exists($@"{Game}\D3D12_Optiscaler"));
        Assert.True(fs.File.Exists($@"{Game}\OptiScaler\fakenvapi.dll"));
        Assert.Equal("dll v2", fs.File.ReadAllText($@"{Game}\dxgi.dll"));

        var manifest = installer.Store.Load(Game)!;
        Assert.Equal("v0.9.5", manifest.Tag);
        Assert.Single(manifest.Backups);
        Assert.Equal(("v0.9.4", Channel.Stable), Installer.RollbackTarget(manifest));
    }

    [Fact]
    public void Rollback_brings_back_edits_the_switch_had_to_drop()
    {
        var fs = NewFs();
        var installer = new Installer(fs);
        installer.Install(Game, R1, V1, "dxgi.dll");
        fs.File.WriteAllText($@"{Game}\OptiScaler.ini", "[Upscalers]\nDx12Upscaler=auto\n[Spoofing]\nDxgi=auto\nOldKey=7\n");

        var away = installer.Switch(Game, R2, V2);
        Assert.Equal("OldKey", Assert.Single(away.IniReport!.Dropped).Key.Key);
        Assert.Single(installer.Store.Load(Game)!.SetAside);

        var back = installer.Switch(Game, R1, V1, action: "Rolled back");
        Assert.Equal("OldKey", Assert.Single(back.IniReport!.Restored).Key);
        Assert.Equal("7", IniMerger.Parse(fs.File.ReadAllText($@"{Game}\OptiScaler.ini"))[new IniKey("Spoofing", "OldKey")]);
        Assert.Empty(installer.Store.Load(Game)!.SetAside);
    }

    [Fact]
    public void Switch_then_uninstall_still_restores_original_folder()
    {
        var fs = NewFs();
        fs.AddFile($@"{Game}\dxgi.dll", new MockFileData("reshade"));
        var before = Snapshot(fs);
        var installer = new Installer(fs);

        installer.Install(Game, R1, V1, "dxgi.dll", ConflictResolution.BackupAndReplace);
        installer.Switch(Game, R2, V2, proxyName: "winmm.dll");
        installer.Switch(Game, R1, V1, action: "Rolled back");
        installer.Uninstall(Game);

        Assert.Equal(before, Snapshot(fs));
    }

    [Fact]
    public void Failed_switch_rolls_back_to_previous_install()
    {
        var fs = NewFs();
        var installer = new Installer(fs);
        installer.Install(Game, R1, V1, "dxgi.dll");
        var before = Snapshot(fs);

        // a stranger's file sits where the new version wants to write
        fs.AddFile($@"{Game}\OptiScaler\fakenvapi.dll", new MockFileData("someone else's"));
        var withStranger = Snapshot(fs);

        Assert.Throws<ConflictException>(() => installer.Switch(Game, R2, V2));
        Assert.Equal(withStranger, Snapshot(fs));
        Assert.Equal("v0.9.4", installer.Store.Load(Game)!.Tag);
        Assert.NotEqual(before.Count, withStranger.Count);
    }

    [Fact]
    public void Repair_restores_missing_files_but_leaves_ini()
    {
        var fs = NewFs();
        var installer = new Installer(fs);
        installer.Install(Game, R2, V2, "dxgi.dll");
        fs.File.Delete($@"{Game}\OptiScaler\fakenvapi.dll");
        fs.File.WriteAllText($@"{Game}\OptiScaler.ini", "[Spoofing]\nDxgi=false\n");

        var inspector = new GameInspector(fs);
        var game = new GameEntry { Id = "t", Name = "t", ExeDirectory = Game };
        Assert.Equal(GameState.Broken, inspector.Inspect(game).State);

        Assert.False(fs.File.Exists($@"{Game}\!! EXTRACT ALL FILES TO GAME FOLDER !!"));
        Assert.False(fs.File.Exists($@"{Game}\OptiScaler\Streamlined_fetcher_windows.bat"));
        Assert.Equal(1, installer.Repair(Game, V2));
        Assert.Equal(GameState.Installed, inspector.Inspect(game).State);
        Assert.Equal("[Spoofing]\nDxgi=false\n", fs.File.ReadAllText($@"{Game}\OptiScaler.ini"));
    }

    [Fact]
    public void Manual_install_is_detected_and_blocked()
    {
        var fs = NewFs();
        fs.AddFile($@"{Game}\OptiScaler.ini", new MockFileData("[x]"));
        var game = new GameEntry { Id = "t", Name = "t", ExeDirectory = Game };

        Assert.Equal(GameState.Unmanaged, new GameInspector(fs).Inspect(game).State);
        Assert.Throws<UnmanagedInstallException>(() => new Installer(fs).Install(Game, R1, V1, "dxgi.dll"));
    }

    [Fact]
    public void Inspector_reports_update_modified_and_pin()
    {
        var fs = NewFs();
        var installer = new Installer(fs);
        installer.Install(Game, R1, V1, "dxgi.dll");
        var game = new GameEntry { Id = "t", Name = "t", ExeDirectory = Game };
        var inspector = new GameInspector(fs);
        var latest = new Dictionary<Channel, ReleaseInfo> { [Channel.Stable] = R2 };

        Assert.Equal(GameState.UpdateAvailable, inspector.Inspect(game, latest).State);

        installer.SetPinned(Game, true);
        Assert.Equal(GameState.Installed, inspector.Inspect(game, latest).State);

        fs.File.WriteAllText($@"{Game}\OptiScaler.ini", "edited");
        Assert.Equal(GameState.Installed, inspector.Inspect(game, latest).State);

        fs.File.WriteAllText($@"{Game}\dxgi.dll", "patched");
        Assert.Equal(GameState.Modified, inspector.Inspect(game, latest).State);
    }

    [Fact]
    public void Anti_cheat_is_detected()
    {
        var fs = NewFs();
        fs.AddFile(@"C:\Games\Starfall\EasyAntiCheat\Settings.json", new MockFileData("{}"));
        Assert.Equal(["EasyAntiCheat"], new GameInspector(fs).DetectAntiCheat(@"C:\Games\Starfall"));
    }

    [Fact]
    public void Skipped_component_is_left_out_and_kept_across_switches()
    {
        var fs = NewFs();
        fs.AddFile($@"{V1}\OptiScaler_0.9.4\fakenvapi.dll", new MockFileData("nvapi v1"));
        fs.AddFile($@"{V1}\OptiScaler_0.9.4\fakenvapi.ini", new MockFileData("[fakenvapi]"));
        var installer = new Installer(fs);

        Assert.Equal([Components.Fakenvapi], installer.ComponentsIn(V1).Select(c => c.Id));
        Assert.DoesNotContain("fakenvapi.dll", installer.PlannedFiles(V1, "dxgi.dll", [Components.Fakenvapi]));

        installer.Install(Game, R1, V1, "dxgi.dll", skip: [Components.Fakenvapi]);
        Assert.False(fs.File.Exists($@"{Game}\fakenvapi.dll"));
        Assert.False(fs.File.Exists($@"{Game}\fakenvapi.ini"));
        Assert.Equal([Components.Fakenvapi], installer.Store.Load(Game)!.Skipped);

        // v2 keeps it in a subfolder; the choice still applies
        installer.Switch(Game, R2, V2);
        Assert.False(fs.File.Exists($@"{Game}\OptiScaler\fakenvapi.dll"));

        // changing the choice on the same version adds it
        installer.Switch(Game, R2, V2, skip: []);
        Assert.True(fs.File.Exists($@"{Game}\OptiScaler\fakenvapi.dll"));
        Assert.Empty(installer.Store.Load(Game)!.Skipped);

        installer.Uninstall(Game);
        Assert.DoesNotContain(fs.AllFiles, f => f.StartsWith($@"{Game}\OptiScaler", StringComparison.OrdinalIgnoreCase));
    }
}
