// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text;

namespace TCGEngine.Games.Magic;

/// <summary>
/// The codes other deck tools write for a set, by the set's name.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why a table.</b> The catalogue names a card's set in full ("Dominaria"). Arena and the deck sites write
/// <c>4 Llanowar Elves (DOM) 168</c> and XMage writes <c>4 [DOM:168] Llanowar Elves</c>. A printing request has
/// no fallback, so without the step from code to name every such line named a printing the engine could not
/// find and the whole deck was refused. The step is a lookup in a list of sets
/// (<c>Data/SetCodes.txt</c>, built by <c>tools/generate_magic_set_codes.py</c> from Scryfall's and XMage's set
/// lists); nothing is derived from the letters of a code or a name.
/// </para>
/// <para>
/// <b>A code can name several sets.</b> The tools do not agree everywhere: <c>MED</c> is Mythic Edition for
/// Scryfall and Masters Edition for XMage. <see cref="NamesFor"/> returns every set a code is used for, and the
/// caller keeps its own rule that a request matching two printings matches none.
/// </para>
/// </remarks>
public static class MagicSetCodes
{
    private sealed record Table(
        Dictionary<string, string> CodeByName,
        Dictionary<string, string> XMageCodeByName,
        Dictionary<string, IReadOnlyCollection<string>> NamesByCode);

    private static readonly Lazy<Table> Source = new(Load);

    /// <summary>The code to write for a set of this name so that other tools read it, or null when no list has one.</summary>
    public static string? CodeFor(string setName) =>
        string.IsNullOrWhiteSpace(setName) ? null : Source.Value.CodeByName.GetValueOrDefault(setName.Trim());

    /// <summary>The code XMage writes for a set of this name, where its own list differs from the others'.</summary>
    public static string? XMageCodeFor(string setName) =>
        string.IsNullOrWhiteSpace(setName) ? null
            : Source.Value.XMageCodeByName.GetValueOrDefault(setName.Trim()) ?? Source.Value.CodeByName.GetValueOrDefault(setName.Trim());

    /// <summary>Every set name a code is used for, in any tool's list; empty when it is no code.</summary>
    public static IReadOnlyCollection<string> NamesFor(string setCode) =>
        !string.IsNullOrWhiteSpace(setCode) && Source.Value.NamesByCode.TryGetValue(setCode.Trim(), out var names)
            ? names
            : Array.Empty<string>();

    private static Table Load()
    {
        using var stream = typeof(MagicSetCodes).Assembly.GetManifestResourceStream("TCGEngine.Games.Magic.SetCodes.txt")
            ?? throw new InvalidOperationException("The bundled set code list is missing.");
        using var reader = new StreamReader(stream, Encoding.UTF8);

        var codeByName = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var xmageByName = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var namesByCode = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        while (reader.ReadLine() is { } line)
        {
            if (line.Length == 0 || line[0] == '#') continue;
            var parts = line.Split('|');
            if (parts.Length < 2 || parts[0].Length == 0) continue;
            for (var i = 1; i < parts.Length; i++)
            {
                if (parts[i].Length == 0) continue;
                // Name|code other tools write|XMage's code where it differs|codes that are only read.
                if (i == 1) codeByName.TryAdd(parts[0], parts[i]);
                if (i == 2) xmageByName.TryAdd(parts[0], parts[i]);
                if (!namesByCode.TryGetValue(parts[i], out var names)) namesByCode[parts[i]] = names = new List<string>();
                if (!names.Contains(parts[0], StringComparer.OrdinalIgnoreCase)) names.Add(parts[0]);
            }
        }

        return new Table(codeByName, xmageByName, namesByCode.ToDictionary(pair => pair.Key,
            pair => (IReadOnlyCollection<string>)pair.Value.ToArray(), StringComparer.OrdinalIgnoreCase));
    }
}
