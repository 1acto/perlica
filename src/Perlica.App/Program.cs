using Velopack;

namespace Perlica.App;

/// <summary>
/// Entry point. Velopack runs first: when Setup.exe or an update starts Perlica with an install, update or
/// uninstall hook, it does its work and exits before any window opens. Then WinUI starts as usual.
/// </summary>
public static class Program
{
    [STAThread]
    public static void Main()
    {
        VelopackApp.Build().Run();
        XamlGeneratedProgram.XamlGeneratedMain();
    }
}
