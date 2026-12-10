using System;
using System.IO;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Studio.Models;
using Studio.ViewModels;

namespace Studio.Views;

public partial class TestWorkspaceView : UserControl
{
    public TestWorkspaceView()
    {
        InitializeComponent();
    }

    private async void DownloadConfiguration(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button button ||
            DataContext is not TestWorkspaceViewModel { Project: { UseOpenStudyKitServer: false } project } ||
            TopLevel.GetTopLevel(this) is not { } host)
            return;

        var requireCode = RequireExportCode.IsChecked == true;
        button.IsEnabled = false;
        ExportStatus.IsVisible = false;
        try
        {
            var name = string.Join("_", project.Name.Split(Path.GetInvalidFileNameChars()));
            var file = await host.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Download signed study configuration",
                SuggestedFileName = $"{name}.osk",
                DefaultExtension = "osk",
                ShowOverwritePrompt = true,
                FileTypeChoices = [new FilePickerFileType("OpenStudyKit package") { Patterns = ["*.osk"] }]
            });
            if (file is null) return;
            var path = file.TryGetLocalPath() ?? throw new IOException("Choose a local destination for the package.");
            var code = DraftPackageExporter.Export(project, path, requireCode);
            ExportStatus.Text = requireCode
                ? $"Package saved. Share this four-digit code separately: {code}"
                : "Package saved. Participants can continue without a code.";
            ExportStatus.IsVisible = true;
        }
        catch (Exception error)
        {
            ExportStatus.Text = $"Could not save package: {error.Message}";
            ExportStatus.IsVisible = true;
        }
        finally { button.IsEnabled = true; }
    }
}
