using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Participant;

internal sealed class ParticipantPreferences
{
    public static string LocalDirectory { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OpenStudyKit", "Participant");

    private readonly string _directory;
    private readonly string _path;
    private readonly string _version;
    private Preferences? _saved;

    public ParticipantPreferences(string directory)
    {
        _directory = directory;
        _path = Path.Combine(directory, "preferences.json");
        using var resource = typeof(ParticipantPreferences).Assembly.GetManifestResourceStream("Participant.SoftwareAgreement")
            ?? throw new InvalidOperationException("The software agreement is missing.");
        using var reader = new StreamReader(resource);
        Agreement = reader.ReadToEnd().ReplaceLineEndings("\n").Trim();
        if (Agreement.Length == 0)
            throw new InvalidOperationException("The software agreement is empty.");
        _version = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Agreement)));

        try
        {
            _saved = JsonSerializer.Deserialize<Preferences>(File.ReadAllText(_path));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            // Missing or unreadable preferences require agreement again.
        }
    }

    public string Agreement { get; }
    public string DirectoryPath => _directory;
    public bool HasAccepted => StartupRegistration.IsSupported &&
        _saved is { RunInBackground: true, StartAtSignIn: true } && _saved.AgreementVersion == _version;
    public string AgreementVersion => _version;

    public void Accept()
    {
        if (!StartupRegistration.IsSupported)
            throw new PlatformNotSupportedException("Participant requires Windows or macOS.");
        var preferences = new Preferences(_version, DateTimeOffset.UtcNow, true, true);
        Directory.CreateDirectory(_directory);
        var pending = Path.Combine(_directory, $"preferences-{Guid.NewGuid():N}.tmp");
        try
        {
            File.WriteAllText(pending, JsonSerializer.Serialize(preferences));
            StartupRegistration.SetEnabled(true);
            try
            {
                File.Move(pending, _path, overwrite: true);
            }
            catch
            {
                StartupRegistration.SetEnabled(HasAccepted);
                throw;
            }
            _saved = preferences;
        }
        finally
        {
            File.Delete(pending);
        }
    }

    public void Withdraw()
    {
        StartupRegistration.SetEnabled(false);
        File.Delete(_path);
        _saved = null;
    }

    private sealed record Preferences(string AgreementVersion, DateTimeOffset AcceptedAtUtc, bool RunInBackground, bool StartAtSignIn);
}
