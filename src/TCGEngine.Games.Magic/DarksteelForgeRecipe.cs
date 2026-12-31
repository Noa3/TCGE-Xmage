// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class DarksteelForgeRecipe
{
    internal const string Name = "Darksteel Forge";
    internal const string Text = "Artifacts you control have indestructible.";
    private const string IdPrefix = "darksteel-forge|";

    private static bool IsPrinting(string id, string? edition, string? collector, string? rarity) =>
        (id, edition, collector, rarity) is
            ("darksteel-forge|darksteel", "Darksteel", "110", "R") or
            ("darksteel-forge|planechase", "Planechase", "111", "R") or
            ("darksteel-forge|magic-2014", "Magic 2014", "206", "M") or
            ("darksteel-forge|double-masters", "Double Masters", "248", "M");

    internal static OracleInterpreter.Result Read(XmageCard card, string text) =>
        card is { ManaCost: "{9}", Types: [MagicCardTypes.Artifact], Power: "", Toughness: "", Loyalty: null }
        && text == Text && IsPrinting(card.Id, card.SetName, card.CollectorNumber, card.Rarity)
            ? new([new StaticAbility(card.Id + ":static0", Text, [new ArtifactIndestructibility()])], [], [])
            : new([], [card.OracleText], []);

    private static bool Matches(CardDefinition card) => card is
        { Name: Name, Types: [MagicCardTypes.Artifact], PrintedManaCost: "{9}", ManaValue: 9,
            ManaColors.Count: 0, OracleText: Text, RulesText: Text, Keywords.Count: 0,
            Stats: { Power: 0, Toughness: 0, Extra.Count: 0 } }
        && IsPrinting(card.Id, card.SetCode, card.CollectorNumber, card.Rarity);

    private static bool HasGrant(CardDefinition card, IReadOnlyList<ICardAbility> abilities) =>
        abilities is [StaticAbility { Name: Text, Text: "", Effects: [ArtifactIndestructibility] } ability]
        && ability.Id == card.Id + ":static0";

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => Matches(card)
        && pool.GetManaCost(card) is { Value: 9, Colors.Count: 0 }
        && pool.GetTargetSpecs(card).Count == 0 && !pool.HasSpell(card.Id) && HasGrant(card, pool.GetAbilities(card));

    internal static bool Grants(MatchState state, CardInstance recipient)
    {
        if (recipient.Zone != ZoneId.Battlefield || recipient.IsFaceDown
            || !state.TryGetZone(ZoneId.Battlefield, out var battlefield)) return false;
        // Type projection for a land can itself scan battlefield effects. Do not pay for it when
        // no Forge grants protection, or scan off-field cards to find the possible sources.
        foreach (var id in battlefield.Order)
            if (state.Cards.TryGet(id) is { } source && IsGrantingSource(state, source, recipient.Controller))
                return IsArtifact(state, recipient);
        return false;
    }

    internal static bool IsGrantingSource(MatchState state, CardInstance source, PlayerId controller)
    {
        if (!source.DefinitionId.StartsWith(IdPrefix, StringComparison.Ordinal) || source.Zone != ZoneId.Battlefield
            || source.Controller != controller || !MagicRules.HasPrintedAbilities(source)) return false;
        var definition = state.Cards.GetDefinition(source.Id);
        return Matches(definition) && HasGrant(definition, definition.Abilities);
    }

    internal static bool IsArtifact(MatchState state, CardInstance recipient) =>
        MagicRules.HasCurrentType(state, recipient.Id, MagicCardTypes.Artifact);

    private sealed class ArtifactIndestructibility : EffectComponent
    {
        public override string Id => "grant_static:indestructible";
        public override string Describe() => Text;
        // The battlefield characteristic query applies this rule; there is no one-time mutation.
        public override void Resolve(EffectContext ctx) { }
    }
}
