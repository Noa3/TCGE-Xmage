// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Reflection;
using System.Text.Json;

namespace TCGEngine.Client.Updates;

/// <summary>Where this build looks for a newer version of itself, and whose signature it believes.</summary>
/// <remarks>
/// It stands in a file that only the packages carry (<c>Updates/update-source.json</c>, see the README beside it). A build
/// without the file never asks anybody and shows nothing about updates.
/// </remarks>
public sealed record UpdateSource(Uri Latest, string Files, Uri Page, IReadOnlyList<byte[]> Keys)
{
    /// <summary>The source this build names, or null.</summary>
    public static UpdateSource? Current { get; } = Read();

    private static UpdateSource? Read()
    {
        using var file = Assembly.GetExecutingAssembly().GetManifestResourceStream("TCGEngine.Client.UpdateSource.json");
        if (file is null) return null;
        using var text = new StreamReader(file);
        return Parse(text.ReadToEnd());
    }

    /// <summary>Reads the file; null when anything in it is missing or would lead over an open line.</summary>
    public static UpdateSource? Parse(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json); var root = document.RootElement;
            var keys = root.GetProperty("keys").EnumerateArray().Select(key => Convert.FromBase64String(key.GetString() ?? "")).ToArray();
            var files = root.GetProperty("files").GetString() ?? "";
            if (keys.Length == 0 || keys.Any(key => key.Length == 0) || !files.Contains("{version}", StringComparison.Ordinal) || !files.EndsWith('/')) return null;
            if (Safe(root.GetProperty("latest").GetString()) is not { } latest || Safe(root.GetProperty("page").GetString()) is not { } page
                || Safe(files.Replace("{version}", "0.0.0", StringComparison.Ordinal)) is null) return null;
            return new UpdateSource(latest, files, page, keys);
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or FormatException) { return null; }
    }

    /// <summary>The address of a file of a version. The name comes from a signed list and is still only a name.</summary>
    public Uri FileOf(Version version, string name) => new(Files.Replace("{version}", version.ToString(3), StringComparison.Ordinal) + Uri.EscapeDataString(name));

    /// <summary>TLS everywhere; this computer itself is the one exception, for tests of a package.</summary>
    private static Uri? Safe(string? address) =>
        Uri.TryCreate(address, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback) ? uri : null;
}
