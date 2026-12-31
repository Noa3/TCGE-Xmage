// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Destroy each artifact, creature, and enchantment with mana value N or less." (Pernicious Deed's activation once X is
/// announced, read per value by XCostActivation): one simultaneous destruction (CR 701.7) of every permanent that has one
/// of the listed types and whose current mana value is at most N (a token copy's is its copied cost, a plain token's 0).
/// </summary>
internal sealed partial class DestroyEachTypeManaValueAtMostEffect(IReadOnlyList<string> types, int limit) : EffectComponent
{
    [GeneratedRegex(@"\A[Dd]estroy each (?<types>(?:artifact|creature|enchantment|land|planeswalker)(?:(?:, | and |, and | or |, or )(?:artifact|creature|enchantment|land|planeswalker))*) with mana value (?<n>\d+) or less\.?\z",
        RegexOptions.CultureInvariant)]
    private static partial Regex Body();

    internal IReadOnlyList<string> Types { get; } = types;
    internal int Limit { get; } = limit;
    public override string Id => FormattableString.Invariant($"destroy-each-mana-value-at-most:{string.Join("+", Types)}:{Limit}");
    public override string Describe() => FormattableString.Invariant($"destroy each {string.Join(", ", Types.Select(t => t.ToLowerInvariant()))} with mana value {Limit} or less");

    internal static IReadOnlyList<IEffect>? Read(string body)
    {
        if (Body().Match(body.Trim()) is not { Success: true } match
            || !int.TryParse(match.Groups["n"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var limit)) return null;
        var words = Regex.Split(match.Groups["types"].Value, @",? (?:and|or) |, ");
        if (match.Groups["types"].Value.Contains(" or ", StringComparison.Ordinal)) return null;   // "each artifact or creature" is one kind; not read here
        var types = words.Select(word => word switch
        {
            "artifact" => MagicCardTypes.Artifact, "creature" => MagicCardTypes.Creature, "enchantment" => MagicCardTypes.Enchantment,
            "land" => MagicCardTypes.Land, _ => MagicCardTypes.Planeswalker,
        }).Distinct().ToArray();
        return [new DestroyEachTypeManaValueAtMostEffect(types, limit)];
    }

    public override void Resolve(EffectContext context)
    {
        var victims = context.State.Battlefields
            .Where(card => Types.Any(type => MagicRules.HasCurrentType(context.State, card.Id, type))
                && MagicPermanentManaValue.Of(context.State, card) <= Limit)
            .Select(card => card.Id).ToArray();
        if (victims.Length == 0)
        {
            context.Log(FormattableString.Invariant($"Nothing has mana value {Limit} or less."));
            return;
        }
        context.Runtime.DestroyPermanentsTogether(victims, Describe());
        context.Log(FormattableString.Invariant($"{victims.Length} permanent(s) with mana value {Limit} or less destroyed."));
    }
}
