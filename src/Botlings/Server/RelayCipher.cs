using System.Buffers.Text;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Botlings.Server;

/// <summary>
/// Seals relay digests with AES-GCM under a key derived from the peer token and the topic, so whoever runs the relay
/// can neither read a digest nor forge one, and a digest sealed for one topic does not open on another. The JSON is
/// compressed first so a full digest fits one relay message.
/// </summary>
public sealed class RelayCipher
{
    /// <summary>The longest sealed text; ntfy turns a longer message into an attachment.</summary>
    public const int MaxMessage = 4000;

    const string Prefix = "v1.";
    const int NonceBytes = 12, TagBytes = 16;
    static readonly byte[] Salt = "botlings-relay-v1"u8.ToArray();

    readonly byte[] _key;

    public RelayCipher(string token, string topic) =>
        _key = HKDF.DeriveKey(HashAlgorithmName.SHA256, Encoding.UTF8.GetBytes(token), 32, Salt, Encoding.UTF8.GetBytes(topic));

    public string Seal(RelayDigest digest)
    {
        var plain = Compress(JsonSerializer.SerializeToUtf8Bytes(digest, PeerSync.Json));
        var box = new byte[NonceBytes + plain.Length + TagBytes];
        RandomNumberGenerator.Fill(box.AsSpan(0, NonceBytes));
        using var aes = new AesGcm(_key, TagBytes);
        aes.Encrypt(box.AsSpan(0, NonceBytes), plain, box.AsSpan(NonceBytes, plain.Length), box.AsSpan(NonceBytes + plain.Length));
        return Prefix + Base64Url.EncodeToString(box);
    }

    /// <summary>The digest in a sealed message, or null for anything not sealed with this token and topic.</summary>
    public RelayDigest? Open(string message)
    {
        if (message.Length > MaxMessage * 2 || !message.StartsWith(Prefix, StringComparison.Ordinal))
            return null;
        try
        {
            var box = Base64Url.DecodeFromChars(message.AsSpan(Prefix.Length));
            if (box.Length < NonceBytes + TagBytes)
                return null;
            var plain = new byte[box.Length - NonceBytes - TagBytes];
            using (var aes = new AesGcm(_key, TagBytes))
                aes.Decrypt(box.AsSpan(0, NonceBytes), box.AsSpan(NonceBytes, plain.Length), box.AsSpan(NonceBytes + plain.Length), plain);
            var digest = JsonSerializer.Deserialize<RelayDigest>(Decompress(plain), PeerSync.Json);
            return digest is { Host.Length: > 0, Agents.Count: <= PeerInput.MaxSnapshots } ? digest : null;
        }
        catch (Exception e) when (e is FormatException or CryptographicException or JsonException or InvalidDataException)
        {
            return null;
        }
    }

    static byte[] Compress(byte[] data)
    {
        using var output = new MemoryStream();
        using (var zip = new DeflateStream(output, CompressionLevel.SmallestSize))
            zip.Write(data);
        return output.ToArray();
    }

    /// <summary>Inflates at most <see cref="PeerInput.MaxBodyBytes"/>, so a small message cannot unpack into a huge one.</summary>
    static byte[] Decompress(byte[] data)
    {
        using var zip = new DeflateStream(new MemoryStream(data), CompressionMode.Decompress);
        using var output = new MemoryStream();
        var buffer = new byte[8192];
        int read;
        while ((read = zip.Read(buffer)) > 0)
        {
            if (output.Length + read > PeerInput.MaxBodyBytes)
                throw new InvalidDataException("Digest too large.");
            output.Write(buffer, 0, read);
        }
        return output.ToArray();
    }
}
