using Perlica.Core;

namespace Perlica.Core.Tests;

public sealed class ExeLocatorTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "perlica-exe-" + Guid.NewGuid().ToString("N")[..8]);

    private void Exe(string rel, long mb)
    {
        var path = Path.Combine(_root, rel);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var f = File.Create(path);
        f.SetLength(mb * 1024 * 1024); // sparse enough for a test
    }

    [Fact]
    public void Launcher_only_folder_gives_no_guess()
    {
        // what a Wuthering Waves style Steam folder looks like: launcher + embedded WebView, game elsewhere
        Exe(@"3.1.0.1\KRWebViewRuntime\msedgewebview2.exe", 3);
        Exe(@"3.1.0.1\KRWebViewRuntime\elevated_tracing_service.exe", 2);
        Exe(@"3.1.0.1\launcher.exe", 1);
        Exe(@"launcher.exe", 1);
        Exe(@"uninst.exe", 1);
        Assert.Null(ExeLocator.FindMainExe(_root));
    }

    [Fact]
    public void Prefers_unreal_shipping_exe()
    {
        Exe(@"Game.exe", 1);
        Exe(@"Client\Binaries\Win64\Client-Win64-Shipping.exe", 90);
        Exe(@"Engine\Binaries\Win64\CrashReportClient.exe", 30);
        Assert.EndsWith(@"Client-Win64-Shipping.exe", ExeLocator.FindMainExe(_root));
    }

    [Fact]
    public void Picks_large_exe_in_plain_layout()
    {
        Exe(@"TheGame.exe", 60);
        Exe(@"tools\editor.exe", 80);
        Exe(@"_CommonRedist\vc_redist.x64.exe", 25);
        Assert.EndsWith(@"TheGame.exe", ExeLocator.FindMainExe(_root));
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { /* temp folder; leftovers are harmless */ }
    }
}
