// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>A bounded non-targeted destruction sweep for one or more visible permanent types.</summary>
/// <remarks>
/// <para>
/// The printed card text is a list: "Destroy all lands.", "Destroy all artifacts." and
/// "Destroy all artifacts and enchantments." The list is one instruction, so it is one effect: a
/// spell that destroyed artifacts but forgot the enchantments in the same sentence would be a card
/// that does something visibly less than what it says, and the audit could not see the difference.
/// </para>
/// <para>
/// Creatures are not in this type. Their sweep is <see cref="SweepCreaturesEffect"/>, which carries
/// the printed "They can't be regenerated" clause and the token retirement a creature sweep needs,
/// and a face-down permanent whose printed types are concealed is a live creature there (CR 708.2a)
/// but is not readable as one from the printed type line here. Mixing the two in one effect would
/// quietly drop a morph creature from a sweep that names creatures.
/// </para>
/// </remarks>
public sealed class SweepTypedPermanentsEffect : EffectComponent
{
    /// <summary>The permanent types this sweep destroys, in printed order.</summary>
    public IReadOnlyList<string> PermanentTypes { get; }

    public SweepTypedPermanentsEffect(params string[] permanentTypes)
    {
        ArgumentNullException.ThrowIfNull(permanentTypes);
        if (permanentTypes.Length == 0)
            throw new ArgumentOutOfRangeException(nameof(permanentTypes));
        var seen = new List<string>(permanentTypes.Length);

        foreach (var type in permanentTypes)
        {
            if (type is not (MagicCardTypes.Artifact or MagicCardTypes.Enchantment or MagicCardTypes.Land))
                throw new ArgumentOutOfRangeException(nameof(permanentTypes));
            // A repeated type would print "destroy all lands and lands" and count the same board twice.
            if (seen.Contains(type, StringComparer.Ordinal))
                throw new ArgumentOutOfRangeException(nameof(permanentTypes));
            seen.Add(type);
        }

        PermanentTypes = seen;
    }

    /// <summary>The single type this sweep destroys, kept for readers that name one type.</summary>
    public string PermanentType => PermanentTypes.Count == 1
        ? PermanentTypes[0]
        : throw new InvalidOperationException("This sweep covers more than one permanent type.");

    public override string Id =>
        $"destroy_all_{string.Join("_", PermanentTypes.Select(Plural))}";

    public override string Describe() => $"destroy all {PrintedTypes}";

    private static string Plural(string type) => type.ToLowerInvariant() + "s";

    /// <summary>The swept types as the card prints them: "lands", "artifacts and enchantments".</summary>
    private string PrintedTypes => Join(PermanentTypes.Select(Plural).ToArray());

    /// <summary>"lands", "artifacts and enchantments" - the same list the card prints.</summary>
    private static string Join(string[] parts) => parts.Length switch
    {
        1 => parts[0],
        2 => parts[0] + " and " + parts[1],
        _ => string.Join(", ", parts, 0, parts.Length - 1) + ", and " + parts[^1],
    };

    public override void Resolve(EffectContext ctx)
    {
        // Freeze eligible recipients before moving any source; concealed printed types are not current types.
        var recipients = ctx.State.Battlefields.Where(card => !card.IsFaceDown
            && PermanentTypes.Any(type => ctx.State.Cards.GetDefinition(card.Id).HasType(type))).ToList();
        var removed = 0;
        foreach (var card in recipients)
        {
            // Shared runtime preserves owner graveyards, token retirement and destruction permission.
            ctx.Runtime.DestroyPermanent(card.Id, "typed board sweep");
            if (ctx.State.Cards.TryGet(card.Id) is not { Zone.Kind: ZoneKind.Battlefield }) removed++;
        }
        ctx.Log($"{removed} {PrintedTypes} destroyed.");
    }
}
