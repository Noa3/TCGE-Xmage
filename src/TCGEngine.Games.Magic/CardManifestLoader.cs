// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Reflection;
using System.Text.Json;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Reads card manifests and applies them to a pool.
/// </summary>
/// <remarks>
/// <para>
/// Manifests live in the repository under <c>Data/CardManifests/&lt;first letter&gt;/</c>, sharded so
/// a future three thousand manifests are not one directory listing, and they ship as embedded
/// resources the same way <c>VerifiedCommanderIdentities.json</c> does - a match server gets the
/// card logic with the assembly and cannot drift from it.
/// </para>
/// <para>
/// Loading is deliberately total-fail-soft: a manifest whose JSON is broken, or whose names the
/// registry has not bound, is recorded as a gap and the card keeps the interpreter's reading. A
/// catalogue that fails to load because one hand-written file has a comma in the wrong place would
/// punish every card for one card's typo, which is the opposite of how this loader exists.
/// </para>
/// </remarks>
public static class CardManifestLoader
{
    private const string ResourceMarker = ".CardManifests.";

    private static readonly Lazy<(IReadOnlyDictionary<string, CardManifest> Manifests, IReadOnlyList<string> Problems)> Embedded =
        new(LoadEmbeddedManifests);

    /// <summary>Every manifest compiled into the assembly, keyed by card identity (the name slug).</summary>
    public static IReadOnlyDictionary<string, CardManifest> EmbeddedManifests => Embedded.Value.Manifests;

    /// <summary>Malformed embedded resources that could not be assigned to a card identity.</summary>
    public static IReadOnlyList<string> EmbeddedProblems => Embedded.Value.Problems;

    /// <summary>Manifests from a directory tree, keyed by identity. Used by tooling and tests.</summary>
    public static IReadOnlyDictionary<string, CardManifest> LoadDirectory(
        string root,
        ICollection<string>? problems = null)
    {
        var byIdentity = new Dictionary<string, CardManifest>(StringComparer.Ordinal);
        foreach (var file in Directory.EnumerateFiles(root, "*.manifest.json", SearchOption.AllDirectories))
        {
            var manifest = Parse(File.ReadAllText(file), file, out var problem);
            if (manifest is null)
            {
                problems?.Add(problem!);
                continue;
            }
            byIdentity[XmageCard.Slug(manifest.Name)] = manifest;
        }
        return byIdentity;
    }

    /// <summary>Parses one manifest. Null plus a problem string when the file is not valid manifest data.</summary>
    public static CardManifest? Parse(string json, string origin, out string? problem)
    {
        try
        {
            using var document = JsonDocument.Parse(json, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            RejectNullsAndDuplicates(document.RootElement, "$");
            var manifest = JsonSerializer.Deserialize<CardManifest>(json, CardManifest.JsonOptions);
            if (manifest is null || string.IsNullOrWhiteSpace(manifest.Name))
            {
                problem = $"{origin}: no name";
                return null;
            }
            if (manifest.Abilities is null || manifest.Abilities.Count == 0)
            {
                problem = $"{origin}: {manifest.Name} has no abilities";
                return null;
            }
            problem = null;
            return manifest;
        }
        catch (JsonException error)
        {
            problem = $"{origin}: {error.Message}";
            return null;
        }
    }

    private static void RejectNullsAndDuplicates(JsonElement element, string path)
    {
        if (element.ValueKind == JsonValueKind.Null)
        {
            var optional = new[] { ".forPrintings", ".source", ".unmodelled", ".definitionKeywords",
                ".xmageCard", ".certified", ".covers", ".trigger", ".colors", ".filter", ".args",
                ".all", ".any", ".not", ".is-a", ".is-color", ".is-subtype", ".supertype-is",
                ".is-face-down", ".controlled-by", ".has-counter", ".is-blocked", ".is-blocking",
                ".condition", ".interveningIf" };
            if (optional.Any(name => path.EndsWith(name, StringComparison.OrdinalIgnoreCase))) return;
            throw new JsonException($"{path}: required value cannot be null.");
        }
        if (element.ValueKind == JsonValueKind.Array)
        {
            var index = 0;
            foreach (var item in element.EnumerateArray())
                RejectNullsAndDuplicates(item, $"{path}[{index++}]");
        }
        else if (element.ValueKind == JsonValueKind.Object)
        {
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var property in element.EnumerateObject())
            {
                if (!names.Add(property.Name))
                    throw new JsonException($"{path}: duplicate property {property.Name}.");
                RejectNullsAndDuplicates(property.Value, $"{path}.{property.Name}");
            }
        }
    }

    /// <summary>
    /// Registers one manifest's abilities on the pool, replacing what the interpreter would say.
    /// </summary>
    /// <returns>True when the manifest was applied; false when a name is unbound (gap, logged).</returns>
    public static bool Apply(
        MagicCardPool pool,
        CardManifest manifest,
        CardDefinition definition,
        ICollection<CardManifestRegistry.Gap>? gaps = null)
    {
        ArgumentNullException.ThrowIfNull(pool);
        ArgumentNullException.ThrowIfNull(manifest);
        ArgumentNullException.ThrowIfNull(definition);

        if (manifest.Abilities is not { Count: > 0 }
            || manifest.Abilities.Any(a => a is null || a.Kind is null || a.Costs is null
                || a.Targets is null || a.Effects is null
                || a.Costs.Any(c => c is null || c.Kind is null)
                || a.Targets.Any(t => t is null || t.Object is null || t.Zone is null || t.Controller is null)
                || a.Effects.Any(e => e is null || e.Kind is null)))
        {
            gaps?.Add(new CardManifestRegistry.Gap(definition.Id, "Invalid manifest structure."));
            return false;
        }
        var registry = new CardManifestRegistry();
        IReadOnlyList<ICardAbility>? abilities;
        string? missing;
        try
        {
            abilities = registry.Build(manifest, definition, out missing);
        }
        catch (Exception error) when (error is NullReferenceException or ArgumentException or InvalidOperationException)
        {
            gaps?.Add(new CardManifestRegistry.Gap(definition.Id, $"Invalid manifest structure: {error.Message}"));
            return false;
        }
        if (abilities is null)
        {
            gaps?.Add(new CardManifestRegistry.Gap(definition.Id, missing ?? "unknown"));
            return false;
        }

        bool admitted;
        string admissionGap;
        try
        {
            admitted = CardManifestAdmission.Accept(manifest, definition, out admissionGap);
        }
        catch (Exception error) when (error is JsonException or InvalidOperationException or ArgumentException or NullReferenceException)
        {
            gaps?.Add(new CardManifestRegistry.Gap(definition.Id, $"Invalid manifest model: {error.Message}"));
            return false;
        }
        if (!admitted)
        {
            gaps?.Add(new CardManifestRegistry.Gap(definition.Id, admissionGap));
            return false;
        }

        if (!ReferenceEquals(pool.DefinitionById(definition.Id), definition))
        {
            gaps?.Add(new CardManifestRegistry.Gap(definition.Id, "The admitted definition is not the pool's registered printing."));
            return false;
        }

        var appliedSpell = false;
        foreach (var ability in abilities)
        {
            switch (ability)
            {
                case ActivatedAbility spell when spell.Id.EndsWith(":spell", StringComparison.Ordinal):
                    pool.RegisterSpell(definition.Id, spell);
                    if (spell.Targets.Count > 0)
                        pool.WithTargets(definition.Id, spell.Targets.ToArray());
                    appliedSpell = true;
                    break;

                case TriggeredAbility trigger when abilities.Count == 1:
                    pool.ReplaceAdmittedTrigger(definition.Id, trigger);
                    break;

                default:
                    pool.WithAbilities(definition.Id, ability);
                    break;
            }
        }

        return appliedSpell || abilities.Count > 0;
    }

    /// <summary>
    /// The manifest that governs one catalogue row, or null when this identity has none.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Keyed by the card's NAME, not by the row's <c>name|set</c> id, because a behavior belongs to
    /// an identity and a catalogue holds 65,848 printings of 33,892 identities (architecture plan
    /// §1.2, the real-card catalogue policy). Matching on the row id would mean a manifest
    /// for "Terror" applies to exactly one of its eleven printings and the other ten silently keep
    /// the interpreter's reading - one card with two behaviors, which is the bug manifests exist to
    /// prevent.
    /// </para>
    /// <para>
    /// <c>forPrintings</c> is the exception the plan allows: when printings genuinely disagree, the
    /// manifest names the rows it was certified against and serves no other. A row outside that list
    /// is not a mismatch to argue with - it keeps the interpreter's reading and stays visible in the
    /// unread telemetry, so the gap is counted rather than papered over.
    /// </para>
    /// </remarks>
    public static CardManifest? Resolve(
        IReadOnlyDictionary<string, CardManifest>? manifests,
        XmageCard card)
    {
        ArgumentNullException.ThrowIfNull(card);

        if (manifests is null || manifests.Count == 0)
            return null;

        if (!manifests.TryGetValue(XmageCard.Slug(card.Name), out var manifest))
            return null;

        if (manifest.ForPrintings is not { Count: > 0 } printings)
            return manifest;

        // A "#N" suffix marks a repeated row inside one set, not a different printing, so the row a
        // manifest was certified against is the name|set part.
        return printings.Any(p => MatchesPrinting(p, card.Id)) ? manifest : null;
    }

    /// <summary>Matches the base printing or a specific repeated row.</summary>
    public static bool MatchesPrinting(string? claim, string row)
    {
        var suffix = row.IndexOf('#', StringComparison.Ordinal);
        var printing = suffix < 0 ? row : row[..suffix];
        return string.Equals(claim, printing, StringComparison.OrdinalIgnoreCase)
            || string.Equals(claim, row, StringComparison.OrdinalIgnoreCase);
    }

    private static (IReadOnlyDictionary<string, CardManifest>, IReadOnlyList<string>) LoadEmbeddedManifests()
    {
        var assembly = typeof(CardManifestLoader).Assembly;
        var byIdentity = new Dictionary<string, CardManifest>(StringComparer.Ordinal);
        var problems = new List<string>();
        var duplicateIdentities = new HashSet<string>(StringComparer.Ordinal);

        foreach (var resourceName in assembly.GetManifestResourceNames()
                     .Where(n => n.Contains(ResourceMarker, StringComparison.Ordinal))
                     .OrderBy(n => n, StringComparer.Ordinal))
        {
            using var stream = assembly.GetManifestResourceStream(resourceName)!;
            using var reader = new StreamReader(stream);
            var manifest = Parse(reader.ReadToEnd(), resourceName, out var problem);
            if (manifest is null)
                problems.Add(problem ?? $"{resourceName}: invalid manifest");
            else
            {
                var identity = XmageCard.Slug(manifest.Name);
                if (duplicateIdentities.Contains(identity) || !byIdentity.TryAdd(identity, manifest))
                {
                    byIdentity.Remove(identity);
                    duplicateIdentities.Add(identity);
                    problems.Add($"{resourceName}: duplicate manifest identity {manifest.Name}");
                }
            }
        }

        return (byIdentity, problems);
    }
}
