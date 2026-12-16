using System;
using System.IO;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Studio.ViewModels;
using Studio.Models;

namespace Studio.Views;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        PdfDropArea.AddHandler(DragDrop.DragOverEvent, OnPdfDragOver);
        PdfDropArea.AddHandler(DragDrop.DropEvent, OnPdfDrop);
    }

    private void OpenProjectClicked(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: ResearchProject project } && DataContext is MainViewModel viewModel)
            viewModel.OpenProjectCommand.Execute(project);
    }

    private async void ChoosePdfClicked(object? sender, RoutedEventArgs e)
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Choose consent PDF",
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("PDF documents") { Patterns = ["*.pdf"] }]
        });

        if (files.Count > 0)
            SelectPdf(files[0]);
    }

    private void OnPdfDragOver(object? sender, DragEventArgs e)
    {
        var file = e.DataTransfer.TryGetFiles()?.FirstOrDefault();
        e.DragEffects = file is IStorageFile &&
            string.Equals(Path.GetExtension(file.Name), ".pdf", StringComparison.OrdinalIgnoreCase)
            ? DragDropEffects.Copy : DragDropEffects.None;
    }

    private void OnPdfDrop(object? sender, DragEventArgs e)
    {
        var file = e.DataTransfer.TryGetFiles()?.FirstOrDefault();
        if (file is IStorageFile storageFile)
            SelectPdf(storageFile);
    }

    private void SelectPdf(IStorageFile file)
    {
        if (DataContext is not MainViewModel viewModel)
            return;

        var path = file.TryGetLocalPath();
        if (path is null)
            viewModel.ErrorMessage = "Choose a local PDF file.";
        else
            viewModel.SetConsentPdf(path);
    }

    private async void ExportDraftPackageClicked(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel { CreatedProject: { } project } viewModel)
            return;

        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = viewModel.ExportPackageLabel,
            SuggestedFileName = $"{string.Join("_", project.Name.Split(Path.GetInvalidFileNameChars()))}.osk",
            DefaultExtension = "osk",
            ShowOverwritePrompt = true,
            FileTypeChoices = [new FilePickerFileType("OpenStudyKit package") { Patterns = ["*.osk"] }]
        });

        if (file is null)
            return;

        var path = file.TryGetLocalPath();
        if (path is null)
            viewModel.ErrorMessage = "Choose a local destination for the package.";
        else
            viewModel.ExportDraftPackage(path);
    }
}
