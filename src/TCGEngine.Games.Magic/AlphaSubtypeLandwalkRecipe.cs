// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class AlphaSubtypeLandwalkRecipe
{
    private const string Edition = "Limited Edition Alpha";
    private const string KingId = "goblin-king|limited-edition-alpha";
    private const string LordId = "lord-of-atlantis|limited-edition-alpha";

    private sealed record Program(string Id, string LegacySlot, string Text, string PrintedCost,
        MagicMana.ManaCost Cost, SubtypeLandwalkEffect Effect, string Rarity = "R");

    // Physical Alpha #154 and #62 use these legacy catalogue slots; preserve their definition IDs.
    private static readonly Program King = new(KingId, "155",
        "Other Goblin creatures get +1/+1 and have mountainwalk. (They're unblockable as long as defending player controls a Mountain.)",
        "{1}{R}{R}", new(1, [MagicColors.Red, MagicColors.Red]), new("Goblin", "Goblins", MagicKeywords.Mountainwalk));
    private static readonly Program Lord = new(LordId, "63", "Other Merfolk creatures get +1/+1 and have islandwalk.",
        "{U}{U}", new(0, [MagicColors.Blue, MagicColors.Blue]), new("Merfolk", "Merfolk", MagicKeywords.Islandwalk));

    private static readonly IReadOnlyDictionary<(string Name, string Edition), Program> Reprints = BuildReprints();
    private static readonly HashSet<string> PrintingIds = Reprints.Values.Select(program => program.Id)
        .Append(KingId).Append(LordId).ToHashSet(StringComparer.Ordinal);

    private static Program? ForPrinting(string name, string edition) => edition == Edition ? name switch
    {
        "Goblin King" => King,
        "Lord of Atlantis" => Lord,
        _ => null,
    } : Reprints.GetValueOrDefault((name, edition));

    private static Dictionary<(string Name, string Edition), Program> BuildReprints()
    {
        var result = new Dictionary<(string, string), Program>();
        void Add(string name, Program template, params (string Edition, string Slot)[] printings)
        {
            foreach (var (edition, slot) in printings)
                result.Add((name, edition), template with
                {
                    Id = XmageCard.Slug(name) + "|" + XmageCard.Slug(edition), LegacySlot = slot,
                });
        }

        Add("Goblin King", King, ("Unlimited Edition", "155"), ("Revised Edition", "154"), ("Fourth Edition", "216"),
            ("Fifth Edition", "236"), ("Classic Sixth Edition", "185"), ("Seventh Edition", "190"),
            ("Eighth Edition", "190"), ("Ninth Edition", "192"), ("Tenth Edition", "207"));
        Add("Goblin King", King with
        {
            Text = "Other Goblin creatures get +1/+1 and have mountainwalk. (They can't be blocked as long as defending player controls a Mountain.)",
        }, ("Limited Edition Beta", "156"));
        Add("Lord of Atlantis", Lord, ("Limited Edition Beta", "63"), ("Unlimited Edition", "63"), ("Revised Edition", "64"),
            ("Fourth Edition", "82"), ("Fifth Edition", "100"), ("Classic Sixth Edition", "79"), ("Seventh Edition", "83"));
        Add("Lord of Atlantis", Lord with { Rarity = "Special" }, ("Time Spiral Timeshifted", "24"), ("Super Series", "3"));
        Add("Lord of Atlantis", Lord with { Rarity = "M", Text = "Other Merfolk get +1/+1 and have islandwalk." },
            ("Marvel Universe", "56"));
        return result;
    }

    internal static bool IsCandidate(string name, string edition) => ForPrinting(name, edition) is not null;

    private static Program? Match(CardDefinition card) =>
        ForPrinting(card.Name, card.SetCode) is { } program && card.Id == program.Id
        && card.CollectorNumber == program.LegacySlot && card.Rarity == program.Rarity && card.PrintedManaCost == program.PrintedCost
        && card.OracleText == program.Text && card.RulesText == program.Text
        && card.Types is [MagicCardTypes.Creature, var subtype] && subtype == program.Effect.Subtype
        && card.Keywords.Count == 0 && card.Abilities.Count == 0
        && card.Stats is { Power: 2, Toughness: 2, Extra.Count: 0 } && card.ManaValue == program.Cost.Value
        && card.ManaColors.SequenceEqual(program.Cost.Colors.Select(color => color.ToString()))
            ? program : null;

    internal static MagicMana.ManaCost? VerifiedPrice(CardDefinition card) => Match(card)?.Cost;

    internal static bool MatchesEffect(CardDefinition card, IReadOnlyList<IEffect> effects) =>
        Match(card) is { } program && effects is [SubtypeLandwalkEffect effect] && effect == program.Effect;

    internal static ICardAbility? ReadSpell(CardDefinition card, MagicMana.ManaCost? cost)
    {
        if (Match(card) is not { } program || (cost is { } actual
            && (actual.Value != program.Cost.Value || !actual.Colors.SequenceEqual(program.Cost.Colors))))
            return null;
        return new ActivatedAbility(card.Id + ":spell", "Cast " + card.Name, [new MagicManaCost(program.Cost)],
            [], [program.Effect], program.Text);
    }

    internal static int BoardBonusFor(MatchState state, CardInstanceId recipient) => GrantsFor(state, recipient).Count();

    internal static IEnumerable<string> LandwalksFor(MatchState state, CardInstanceId recipient) =>
        GrantsFor(state, recipient).Select(effect => effect.Keyword);

    private static IEnumerable<SubtypeLandwalkEffect> GrantsFor(MatchState state, CardInstanceId recipient)
    {
        if (state.Cards.TryGet(recipient) is not { Zone.Kind: ZoneKind.Battlefield }) yield break;

        foreach (var source in state.Battlefields)
        {
            if (source.Id == recipient || !PrintingIds.Contains(source.DefinitionId) || !MagicRules.HasPrintedAbilities(source))
                continue;
            // Oracle names a subtype, not a controller or a printed card type (CR 109.2).
            if (MagicCardPool.StaticEffectsOf(state.Cards.GetDefinition(source.Id)) is [SubtypeLandwalkEffect effect]
                && MagicRules.HasCurrentSubtype(state, recipient, effect.Subtype))
                yield return effect;
        }
    }

    private sealed class SubtypeLandwalkEffect(string subtype, string plural, string keyword) : EffectComponent
    {
        internal string Subtype { get; } = subtype;
        internal string Keyword { get; } = keyword;
        public override string Id => $"other_subtype_anthem:{Subtype}:{Keyword}";
        public override string Describe() => $"Other {plural} get +1/+1 and have {Keyword}.";

        // Both consumers read the live battlefield; resolution must not stamp lasting modifiers.
        public override void Resolve(EffectContext context) { }
    }
}
