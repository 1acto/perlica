using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Navigation;
using Perlica.App.ViewModels;

namespace Perlica.App.Views;

public sealed partial class ConfigPage : Page
{
    public ConfigViewModel ViewModel { get; private set; } = null!;

    public ConfigPage() => InitializeComponent();

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        ViewModel = new ConfigViewModel((GameViewModel)e.Parameter);
        ViewModel.Load();
        ViewModel.SelectedSection = ViewModel.Sections.FirstOrDefault();
        ViewModel.IsAdvanced = App.Services.Settings.ConfigAdvanced;
        Bindings.Update();
        ModeBar.SelectedItem = ViewModel.IsAdvanced ? AdvancedItem : BasicItem;
        ApplyLayout();
    }

    private void OnModeChanged(SelectorBar sender, SelectorBarSelectionChangedEventArgs args)
    {
        if (ViewModel is null) return;
        var advanced = sender.SelectedItem == AdvancedItem;
        if (advanced == ViewModel.IsAdvanced) return;
        ViewModel.IsAdvanced = advanced;
        App.Services.Settings.ConfigAdvanced = advanced;
        App.Services.SaveSettings();
        ApplyLayout();
    }

    /// <summary>Basic has no section list, so its column and gap go away.</summary>
    private void ApplyLayout()
    {
        SectionsColumn.Width = new GridLength(ViewModel.IsAdvanced ? 220 : 0);
        Body.ColumnSpacing = ViewModel.IsAdvanced ? 24 : 0;
    }

    /// <summary>Leaving with unsaved edits asks first: save, throw away, or stay.</summary>
    public async Task<bool> ConfirmLeaveAsync()
    {
        if (!ViewModel.HasChanges) return true;
        var result = await Dialogs.ShowAsync(new ContentDialog
        {
            Title = "Save your changes?",
            Content = Dialogs.Text($"{ViewModel.ChangesText} in {ViewModel.Game.Name}'s OptiScaler.ini."),
            PrimaryButtonText = "Save",
            SecondaryButtonText = "Don't save",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
            IsPrimaryButtonEnabled = ViewModel.CanSave,
        }, XamlRoot);
        if (result == ContentDialogResult.Primary) return TrySave();
        if (result == ContentDialogResult.Secondary) { ViewModel.DiscardChanges(); return true; }
        return false;
    }

    private async void OnBack(object sender, RoutedEventArgs e)
    {
        if (await ConfirmLeaveAsync() && Frame.CanGoBack) Frame.GoBack();
    }

    private void OnSave(object sender, RoutedEventArgs e) => TrySave();

    private bool TrySave()
    {
        try
        {
            ViewModel.Save();
            return true;
        }
        catch (UnauthorizedAccessException)
        {
            App.Window.ShowError("Administrator permission needed",
                "This game's folder is protected. Close Perlica, then right-click it and choose Run as administrator to save these settings.");
        }
        catch (IOException ex)
        {
            App.Window.ShowError("Couldn't save OptiScaler.ini", ex.Message);
        }
        return false;
    }

    private void OnDiscard(object sender, RoutedEventArgs e) => ViewModel.DiscardChanges();

    private void OnResetSetting(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is SettingViewModel s) s.ResetToAuto();
    }

    private void OnSaveAccelerator(KeyboardAccelerator s, KeyboardAcceleratorInvokedEventArgs e)
    {
        e.Handled = true;
        if (ViewModel.CanSave) TrySave();
    }

    private void OnFindAccelerator(KeyboardAccelerator s, KeyboardAcceleratorInvokedEventArgs e)
    {
        e.Handled = true;
        FindBox.Focus(FocusState.Keyboard);
    }
}
