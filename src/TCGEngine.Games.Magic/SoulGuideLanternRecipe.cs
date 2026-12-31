// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class SoulGuideLanternRecipe
{
    internal const string Name = "Soul-Guide Lantern";
    private const string EntrySuffix = ":event0";
    private const string SweepSuffix = ":sacrifice_exile_opponent_graveyards";
    private const string DrawSuffix = ":sacrifice_draw";
    private const string ExileCard = ", exile target card from a graveyard.";
    private const string Sweep = ": Exile each opponent's graveyard.";
    private const string Draw = ": Draw a card.";

    private static bool MatchesPrinting(string id, string? set, string? number) => (id, set, number) is
        (("soul-guide-lantern|theros-beyond-death", "Theros Beyond Death", "237")
        or ("soul-guide-lantern|phyrexia-all-will-be-one-commander", "Phyrexia: All Will Be One Commander", "142")
        or ("soul-guide-lantern|wilds-of-eldraine", "Wilds of Eldraine", "251")
        or ("soul-guide-lantern|foundations", "Foundations", "680")
        or ("soul-guide-lantern|aetherdrift-commander", "Aetherdrift Commander", "139")
        or ("soul-guide-lantern|edge-of-eternities-commander", "Edge of Eternities Commander", "143")
        or ("soul-guide-lantern|the-zeta-set", "The Zeta Set", "115")
        or ("soul-guide-lantern|the-zeta-set#1", "The Zeta Set", "236")
        or ("soul-guide-lantern|the-zeta-set#2", "The Zeta Set", "357"));

    private static bool MatchesText(string text, out string[] fields)
    {
        fields = text.Split('$');
        return fields is ["When Soul-Guide Lantern enters the battlefield" + ExileCard or "When Soul-Guide Lantern enters" + ExileCard,
                "{T}, Sacrifice Soul-Guide Lantern" + Sweep, "{1}, {T}, Sacrifice Soul-Guide Lantern" + Draw]
            or ["When this artifact enters" + ExileCard, "{T}, Sacrifice this artifact" + Sweep, "{1}, {T}, Sacrifice this artifact" + Draw];
    }

    internal static OracleInterpreter.Result Read(XmageCard card)
    {
        if (card.Name != Name || !MatchesPrinting(card.Id, card.SetName, card.CollectorNumber)
            || card.Types is not [MagicCardTypes.Artifact] || card.ManaCost != "{1}"
            || card.Power.Length != 0 || card.Toughness.Length != 0 || card.Loyalty is not null
            || !MatchesText(card.OracleText, out var fields)) return new([], [card.OracleText], []);

        return new([
            new TriggeredAbility(card.Id + EntrySuffix, Name, TriggerType.OnEnterBattlefield, [],
                [MagicTargets.CardInAnyGraveyard], [new ExileEffect()], fields[0]),
            new ActivatedAbility(card.Id + SweepSuffix, "Exile each opponent's graveyard",
                [new TapCost(), new SacrificeCost(1)], [], [new ExileOpponentGraveyardsEffect()], fields[1]),
            new ActivatedAbility(card.Id + DrawSuffix, "Draw a card",
                [new MagicManaCost(new MagicMana.ManaCost(1, [])), new TapCost(), new SacrificeCost(1)],
                [], [new DrawCardsEffect(1)], fields[2]),
        ], [], []);
    }

    private static bool Matches(CardDefinition card, out string[] fields) => MatchesText(card.OracleText, out fields)
        && card.Name == Name && MatchesPrinting(card.Id, card.SetCode, card.CollectorNumber)
        && card.Types is [MagicCardTypes.Artifact] && card.PrintedManaCost == "{1}" && card.ManaValue == 1
        && card.ManaColors.Count == 0 && card.RulesText == card.OracleText && card.Keywords.Count == 0
        && card.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 };

    internal static bool IsEntry(TriggeredAbility ability) => ability.Name == Name
        && ability.Id.EndsWith(EntrySuffix, StringComparison.Ordinal) && ability.Trigger == TriggerType.OnEnterBattlefield
        && ability.NeedsOnBattlefield && ability.Step.Length == 0 && ability.Conditions.Count == 0 && ability.Costs.Count == 0
        && ability.Targets is [var target] && ReferenceEquals(target, MagicTargets.CardInAnyGraveyard)
        && ability.Effects is [ExileEffect];

    internal static bool SupportsEntry(CardDefinition card, TriggeredAbility ability) => Matches(card, out var fields)
        && IsEntry(ability) && ability.Id == card.Id + EntrySuffix && ability.Text == fields[0];

    internal static bool SupportsActivation(CardDefinition card, ICardAbility ability) => Matches(card, out var fields)
        && ability is ActivatedAbility { CanActivateOnSelf: true, IsManaAbility: false, Activation.Count: 0, Targets.Count: 0 }
        && (IsSweep(card, ability, fields[1]) || IsDraw(card, ability, fields[2]));

    private static bool IsSweep(CardDefinition card, ICardAbility ability, string text) => ability.Id == card.Id + SweepSuffix
        && ability.Text == text && ability.Costs is [TapCost, SacrificeCost { Count: 1 }]
        && ability.Effects is [ExileOpponentGraveyardsEffect];

    private static bool IsDraw(CardDefinition card, ICardAbility ability, string text) => ability.Id == card.Id + DrawSuffix
        && ability.Text == text && ability.Costs is [MagicManaCost { Cost: { Value: 1, Colors.Count: 0 } }, TapCost, SacrificeCost { Count: 1 }]
        && ability.Effects is [DrawCardsEffect { Count: 1, Who: null }];

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => Matches(card, out var fields)
        && pool.GetManaCost(card) is { Value: 1, Colors.Count: 0 }
        && card.Costs is [MagicManaCost { Cost: { Value: 1, Colors.Count: 0 } }]
        && pool.CostsEntryOf(card.Id) is [MagicManaCost { Cost: { Value: 1, Colors.Count: 0 } }]
        && pool.GetTargetSpecs(card).Count == 0 && pool.TargetsEntryOf(card.Id).Count == 0
        && pool.SpellEntryOf(card.Id) is null && MagicCardPool.StaticEffectsOf(card).Count == 0
        && pool.GetAbilities(card) is [TriggeredAbility entry, ActivatedAbility sweep, ActivatedAbility draw]
        && SupportsEntry(card, entry) && SupportsActivation(card, sweep) && IsSweep(card, sweep, fields[1])
        && SupportsActivation(card, draw) && IsDraw(card, draw, fields[2]);
}

internal sealed class ExileOpponentGraveyardsEffect : EffectComponent
{
    public override string Id => "exile-opponent-graveyards";
    public override string Describe() => "exile each opponent's graveyard";

    public override void Resolve(EffectContext context) => context.Runtime.ExileGraveyardsTogether(
        context.Runtime.OpponentsOf(context.Controller));
}
