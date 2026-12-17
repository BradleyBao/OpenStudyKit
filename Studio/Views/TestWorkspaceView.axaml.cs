using System;
using System.IO;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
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
            DataContext is not TestWorkspaceViewModel { Project.UseOpenStudyKitServer: false } workspace ||
            TopLevel.GetTopLevel(this) is not { } host)
            return;

        var requireCode = workspace.RequireExportCode;
        button.IsEnabled = EditProjectButton.IsEnabled = false;
        try
        {
            var name = string.Join("_", workspace.Project.Name.Split(Path.GetInvalidFileNameChars()));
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
            workspace.ExportPackage(path, requireCode);
        }
        catch (Exception error)
        {
            workspace.PackageExportStatus = $"Could not save package: {error.Message}";
        }
        finally { button.IsEnabled = EditProjectButton.IsEnabled = true; }
    }
}
