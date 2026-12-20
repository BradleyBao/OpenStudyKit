using System.Security.Cryptography;
using System.Text;

namespace Participant;

internal static class ParticipantIdentity
{
    private const string Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789";
    private const int Length = 7;

    public static string LoadOrCreate(string directory)
    {
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "participant-id.txt");
        if (File.Exists(path)) return Read(path);

        var id = string.Create(Length, Alphabet, static (buffer, alphabet) =>
        {
            for (var index = 0; index < buffer.Length; index++)
                buffer[index] = alphabet[RandomNumberGenerator.GetInt32(alphabet.Length)];
        });
        var pending = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            File.WriteAllText(pending, id, Encoding.ASCII);
            try { File.Move(pending, path); }
            catch (IOException) when (File.Exists(path)) { return Read(path); }
            return id;
        }
        finally { File.Delete(pending); }
    }

    private static string Read(string path)
    {
        var id = File.ReadAllText(path).Trim();
        if (id.Length != Length || id.Any(character => !Alphabet.Contains(character)))
            throw new InvalidDataException("The saved Participant ID is invalid.");
        return id;
    }
}
