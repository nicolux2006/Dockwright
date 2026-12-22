using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Dockwright.Core.Updates;

public sealed record UpdateFile(string Name, string Sha256, long Size);

/// <summary>Published with every release as update.json next to its signature update.json.sig.</summary>
public sealed record UpdateManifest(string Version, List<UpdateFile> Files);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(UpdateManifest))]
public sealed partial class UpdateJson : JsonSerializerContext;

/// <summary>
/// The program files carry no Windows signature, so updates are trusted only through this key: the
/// manifest is signed (ECDSA P-256) and contains the hash of every file.
/// </summary>
public sealed class UpdateVerifier(string publicKey)
{
    /// <summary>The file to install, or null if the release is not newer. Throws if anything is wrong.</summary>
    public UpdateFile? Check(byte[] manifest, string signature, Version current, string fileName)
    {
        if (!IsSigned(manifest, signature)) throw new InvalidDataException("update manifest is not signed with the expected key");
        UpdateManifest? content;
        try { content = JsonSerializer.Deserialize(manifest, UpdateJson.Default.UpdateManifest); }
        catch (JsonException e) { throw new InvalidDataException("update manifest is unreadable", e); }
        if (content?.Files is null || !Version.TryParse(content.Version, out var version) || version.Build < 0 || version.Revision >= 0)
            throw new InvalidDataException($"unexpected version '{content?.Version}'");
        if (version <= new Version(current.Major, current.Minor, Math.Max(current.Build, 0))) return null;
        return content.Files.Find(f => f.Name == fileName) ?? throw new InvalidDataException($"release has no {fileName}");
    }

    public static bool Matches(Stream content, UpdateFile file)
        => content.Length == file.Size && Convert.ToHexString(SHA256.HashData(content)).Equals(file.Sha256, StringComparison.OrdinalIgnoreCase);

    bool IsSigned(byte[] manifest, string signature)
    {
        try
        {
            using var key = ECDsa.Create();
            key.ImportSubjectPublicKeyInfo(Convert.FromBase64String(publicKey), out _);
            return key.VerifyData(manifest, Convert.FromBase64String(signature.Trim()), HashAlgorithmName.SHA256);
        }
        catch (Exception e) when (e is FormatException or CryptographicException) { return false; }
    }
}
