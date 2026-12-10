using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Platform.Storage;
using OpenStudyKit;

namespace Participant;

internal sealed class StudyWindow : Window
{
    private readonly StackPanel _panel = new() { Margin = new Avalonia.Thickness(24), Spacing = 12 };
    private readonly string _local = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OpenStudyKit", "Participant");

    public StudyWindow()
    {
        Title = "OpenStudyKit Participant";
        Width = 680;
        Height = 580;
        Content = new ScrollViewer { Content = _panel };
        ImportPage();
    }

    private void Label(string text) => _panel.Children.Add(new TextBlock { Text = text, TextWrapping = Avalonia.Media.TextWrapping.Wrap });
    private Button Button(string text, Action action)
    {
        var button = new Button { Content = text, HorizontalAlignment = HorizontalAlignment.Left };
        button.Click += (_, _) => action();
        _panel.Children.Add(button);
        return button;
    }

    private void ImportPage()
    {
        _panel.Children.Clear();
        Label("Open a signed research package");
        var choose = new Button { Content = "Choose .osk file" };
        _panel.Children.Add(choose);
        var status = new TextBlock { TextWrapping = Avalonia.Media.TextWrapping.Wrap };
        _panel.Children.Add(status);
        choose.Click += async (_, _) =>
        {
            choose.IsEnabled = false;
            try
            {
                var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
                {
                    Title = "Choose a signed study",
                    FileTypeFilter = [new FilePickerFileType("OpenStudyKit study") { Patterns = ["*.osk"] }]
                });
                if (files.Count == 0) return;
                using var source = await files[0].OpenReadAsync();
                using var zip = new ZipArchive(source, ZipArchiveMode.Read);
                if (zip.Entries.Count > 8 || zip.Entries.Select(e => e.FullName).Distinct(StringComparer.Ordinal).Count() != zip.Entries.Count)
                    throw new InvalidDataException("Unexpected package entries.");
                var config = StudySignature.Read(zip, "experiment.json", 1024 * 1024);
                var pdf = StudySignature.Read(zip, "consent/document.pdf", 20 * 1024 * 1024, true);
                var key = StudySignature.Read(zip, "signing-key.bin", 512);
                var signature = StudySignature.Read(zip, "signature.sig", 256);
                using var signer = ECDsa.Create();
                signer.ImportSubjectPublicKeyInfo(key, out var consumed);
                var digest = StudySignature.Digest(config, pdf);
                if (consumed != key.Length || signer.KeySize != 256 || !signer.VerifyHash(digest, signature))
                    throw new CryptographicException("Invalid study signature.");
                using var document = JsonDocument.Parse(config);
                var study = document.RootElement.Clone();
                if (!study.TryGetProperty("Id", out var id) || !id.TryGetGuid(out _))
                    throw new InvalidDataException("Missing study ID.");
                var packageDigest = Convert.ToHexString(digest);
                var fingerprint = Convert.ToHexString(SHA256.HashData(key));
                if (!study.TryGetProperty("RequireVerificationCode", out var required) || required.ValueKind != JsonValueKind.False)
                    CodePage(StudySignature.Code(signature), () => PermissionsPage(study, pdf, packageDigest, fingerprint));
                else
                    PermissionsPage(study, pdf, packageDigest, fingerprint);
            }
            catch (Exception error) { status.Text = error.Message; }
            finally { choose.IsEnabled = true; }
        };
    }

    private void CodePage(string expected, Action next)
    {
        _panel.Children.Clear();
        Label("Enter the four-digit code supplied separately by the researcher.");
        var input = new TextBox { MaxLength = 4, PlaceholderText = "0000" };
        var status = new TextBlock();
        _panel.Children.Add(input);
        Button("Continue", () =>
        {
            if (input.Text?.Trim() == expected) next();
            else status.Text = "The code does not match this package.";
        });
        _panel.Children.Add(status);
        Button("Choose another file", ImportPage);
    }

    private static string Field(JsonElement study, string name) =>
        study.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() ?? "" : "";

    private static bool Enabled(JsonElement study, string name) =>
        study.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.True;

    private void PermissionsPage(JsonElement study, byte[] pdf, string digest, string signer)
    {
        _panel.Children.Clear();
        Label(Field(study, "Title"));
        Label(Field(study, "Description"));
        Label($"Researcher: {Field(study, "Researcher")} · {Field(study, "Contact")}");
        Label("Data collection and permissions");
        var notices = new List<string>();
        if (Enabled(study, "CollectMouseActivity")) notices.Add("Mouse activity: mouse events and any selected coordinates or foreground context. macOS may require Input Monitoring and Accessibility.");
        if (Enabled(study, "CollectWindowActivity")) notices.Add("Window activity: selected window events and context. macOS may require Accessibility.");
        if (Enabled(study, "CollectIdleActivity")) notices.Add("Session activity: active and idle states and optional lock and sleep markers.");
        if (Enabled(study, "CollectKeyboardMetadata")) notices.Add("Keyboard activity: counts, selected key names and optional press timestamps. macOS may require Input Monitoring.");
        if (Enabled(study, "CollectTimer")) notices.Add("Experiment timer: elapsed time.");
        Label(notices.Count == 0 ? "The researcher selected no collectors." : string.Join("\n\n", notices));
        Label($"Data destination: {Field(study, "DataDestination")}");
        Label(Field(study, "DataRetention"));
        Label("This step acknowledges the notice. Your operating system manages its own permissions.");
        Button("Acknowledge and continue", () => ConsentPage(study, pdf, digest, signer));
        Button("Decline", ImportPage);
    }

    private void ConsentPage(JsonElement study, byte[] pdf, string digest, string signer)
    {
        _panel.Children.Clear();
        Label("Research agreement");
        var mode = Field(study, "ConsentMode");
        var text = Field(study, mode == "Url" ? "ConsentUrl" : "ConsentText");
        var reviewed = mode == "Text" && !string.IsNullOrWhiteSpace(text);
        Label(mode == "Pdf" ? "Save the signed consent PDF and read it before agreeing." : text);
        Button? agree = null;
        if (mode == "Pdf" && pdf.Length != 0)
        {
            var save = new Button { Content = "Save consent PDF" };
            _panel.Children.Add(save);
            save.Click += async (_, _) =>
            {
                try
                {
                    var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions { SuggestedFileName = "study-consent.pdf", DefaultExtension = "pdf" });
                    if (file is null) return;
                    using var stream = await file.OpenWriteAsync();
                    stream.SetLength(0);
                    await stream.WriteAsync(pdf);
                    agree!.IsEnabled = true;
                }
                catch (Exception error) { Label(error.Message); }
            };
        }
        if (mode == "Url" && Uri.TryCreate(text, UriKind.Absolute, out var uri) && uri.Scheme == "https")
            Button("I have read the agreement at this address", () => agree!.IsEnabled = true);
        agree = Button("I agree", () =>
        {
            try
            {
                Directory.CreateDirectory(_local);
                var receipt = new { StudyId = study.GetProperty("Id").GetGuid(), PackageDigest = digest, SignerFingerprint = signer,
                    AcceptedAtUtc = DateTimeOffset.UtcNow, PermissionsAcknowledged = true, ConsentAccepted = true };
                File.WriteAllText(Path.Combine(_local, $"{Guid.NewGuid():N}.json"), JsonSerializer.Serialize(receipt));
                _panel.Children.Clear();
                Label("Ready for the study");
                Label("Your consent was saved locally. Study execution is pending.");
                Button("Open another study", ImportPage);
            }
            catch (Exception error) { Label($"Could not save consent: {error.Message}"); }
        });
        agree.IsEnabled = reviewed;
        Button("Decline", ImportPage);
    }
}

