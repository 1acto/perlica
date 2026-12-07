using Microsoft.UI.Xaml;
using Perlica.Core;

namespace Perlica.App;

public partial class App : Application
{
    public static MainWindow Window { get; private set; } = null!;
    public static AppServices Services { get; } = new();

    public App()
    {
        InitializeComponent();
        UnhandledException += (_, e) =>
        {
            Log(e.Exception);
            if (Window is null) return;
            e.Handled = true;
            Window.ShowError("Something went wrong", e.Exception.Message);
        };
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        try
        {
            Window = new MainWindow();
            if (AppPaths.Background)
            {
                // test runs: show without stealing focus from whatever the user is doing
                Window.AppWindow.Show(activateWindow: false);
                Window.AppWindow.MoveInZOrderAtBottom();
            }
            else Window.Activate();
        }
        catch (Exception e)
        {
            Log(e);
            throw;
        }
    }

    /// <summary>Appends to %LOCALAPPDATA%\Perlica\perlica.log so crashes can be reported.</summary>
    public static void Log(Exception e)
    {
        try
        {
            Directory.CreateDirectory(AppPaths.Root);
            File.AppendAllText(Path.Combine(AppPaths.Root, "perlica.log"), $"[{DateTimeOffset.Now:u}] {e}{Environment.NewLine}");
        }
        catch (IOException) { /* logging must never crash the app */ }
    }
}
