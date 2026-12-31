// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;

namespace TCGEngine.Client.Updates;

/// <summary>One package of a version: which system it is for, its file, and what the file has to be.</summary>
public sealed record UpdatePackage(string Platform, string Name, long Bytes, long Unpacked, string Sha256);

/// <summary>What a released version says about itself (<c>update.json</c> of the release), once its signature was checked.</summary>
public sealed record UpdateManifest(Version Version, IReadOnlyList<UpdatePackage> Packages, IReadOnlyDictionary<string, IReadOnlyList<string>> News)
{
    /// <summary>The list, or null when no known key signed exactly these bytes or they do not make sense.</summary>
    /// <remarks>Nothing of an unsigned list is read: whoever can answer for the page must not decide what runs on a player's computer.</remarks>
    public static UpdateManifest? Verified(byte[] list, byte[] signature, IEnumerable<byte[]> keys)
    {
        foreach (var key in keys)
        {
            try
            {
                using var ecdsa = ECDsa.Create(); ecdsa.ImportSubjectPublicKeyInfo(key, out _);
                if (ecdsa.VerifyData(list, signature, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence)) return Parse(list);
            }
            catch (CryptographicException) { }
        }
        return null;
    }

    internal static UpdateManifest? Parse(byte[] list)
    {
        try
        {
            using var document = JsonDocument.Parse(list); var root = document.RootElement;
            if (ReadVersion(root.GetProperty("version").GetString()) is not { } version) return null;
            var packages = new List<UpdatePackage>();
            foreach (var entry in root.GetProperty("packages").EnumerateArray())
            {
                var package = new UpdatePackage(entry.GetProperty("platform").GetString() ?? "", entry.GetProperty("name").GetString() ?? "",
                    entry.GetProperty("bytes").GetInt64(), entry.GetProperty("unpacked").GetInt64(), (entry.GetProperty("sha256").GetString() ?? "").ToLowerInvariant());
                // A name that is more than a name would write somewhere else.
                if (package.Bytes <= 0 || package.Unpacked <= 0 || package.Sha256.Length != 64 || !package.Sha256.All(char.IsAsciiHexDigit)
                    || package.Name.Length is 0 or > 160 || package.Name.StartsWith('.') || !package.Name.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_')) return null;
                packages.Add(package);
            }
            var news = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
            if (root.TryGetProperty("news", out var languages))
                foreach (var language in languages.EnumerateObject()) news[language.Name] = language.Value.EnumerateArray().Select(line => line.GetString() ?? "").Where(line => line.Length > 0).ToArray();
            return packages.Count == 0 ? null : new UpdateManifest(version, packages, news);
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or FormatException) { return null; }
    }

    /// <summary>major.minor.patch and nothing else.</summary>
    public static Version? ReadVersion(string? text)
    {
        var parts = (text ?? "").Split('.');
        return parts.Length == 3 && parts.All(part => part.Length is > 0 and < 6 && part.All(char.IsAsciiDigit))
            ? new Version(Number(parts[0]), Number(parts[1]), Number(parts[2])) : null;
        static int Number(string part) => int.Parse(part, NumberStyles.None, CultureInfo.InvariantCulture);
    }

    public UpdatePackage? For(string platform) => Packages.FirstOrDefault(package => package.Platform == platform);

    /// <summary>What is new, in the reader's language or else in English.</summary>
    public IReadOnlyList<string> NewsIn(string locale) => News.TryGetValue(locale, out var own) && own.Count > 0 ? own : News.GetValueOrDefault("en") ?? [];
}
