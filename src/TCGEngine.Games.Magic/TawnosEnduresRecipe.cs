// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class TawnosEnduresRecipe
{
    internal const string Name = "Tawnos Endures";
    internal const string Printing = "tawnos-endures|alchemy-the-brothers-war";
    internal const string TriggerId = Printing + ":exiled-upkeep";
    internal const string TriggerText = "At the beginning of your upkeep, if this card is exiled, it perpetually gets +1/+1, then you may put it onto the battlefield.";
    private const string Text = "Exile target creature. It gains \"" + TriggerText + "\"";
    private static readonly MagicMana.ManaCost Price = new(0, [MagicColors.White]);

    private static bool Matches(string id, string name, string? set, string? number, string? cost, IReadOnlyList<string> types, string text) =>
        id == Printing && name == Name && set == "Alchemy: The Brothers' War" && number == "3" && cost == "{W}"
        && types is [MagicCardTypes.Instant] && text == Text;

    internal static OracleInterpreter.Result? Read(XmageCard card) =>
        Matches(card.Id, card.Name, card.SetName, card.CollectorNumber, card.ManaCost, card.Types, card.OracleText)
        && card.Power.Length == 0 && card.Toughness.Length == 0 && card.Loyalty is null ? new([], [], []) : null;

    private static bool Matches(CardDefinition card) => card.RulesText == Text && card.Keywords.Count == 0
        && card.Abilities.Count == 0 && card.ManaValue == 0 && card.ManaColors is ["White"] && card.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 }
        && Matches(card.Id, card.Name, card.SetCode, card.CollectorNumber, card.PrintedManaCost, card.Types, card.OracleText);

    internal static ActivatedAbility? Spell(CardDefinition card) => Matches(card)
        ? new(Printing + ":spell", Name, [new MagicManaCost(Price)], [MagicTargets.Creature], [new ExileInstruction()], Text)
        : null;

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => Matches(card)
        && pool.SpellEntryOf(card.Id) is ActivatedAbility { Id: Printing + ":spell", Text: Text, IsManaAbility: false,
            CanActivateOnSelf: true, Activation.Count: 0, Effects: [ExileInstruction], Targets: [var target],
            Costs: [MagicManaCost { Cost: { Value: 0, Colors: [MagicColors.White] } }] }
        && ReferenceEquals(target, MagicTargets.Creature) && pool.GetTargetSpecs(card) is [var castTarget]
        && ReferenceEquals(castTarget, MagicTargets.Creature) && pool.GetManaCost(card) is { Value: 0, Colors: [MagicColors.White] }
        && pool.GetAbilities(card).Count == 0 && MagicCardPool.StaticEffectsOf(card).Count == 0;

    internal static TriggeredAbility Upkeep() => new(TriggerId, Name, TriggerType.OnTurnStart,
        [], [], [new UpkeepInstruction()], TriggerText, needsOnBattlefield: false, step: nameof(MagicPhase.Upkeep));

    internal static bool IsUpkeep(ICardAbility? ability) => ability is TriggeredAbility
    {
        Id: TriggerId, Trigger: TriggerType.OnTurnStart, Text: TriggerText, Step: nameof(MagicPhase.Upkeep),
        Effects: [UpkeepInstruction], Targets.Count: 0, Costs.Count: 0, Conditions.Count: 0, NeedsOnBattlefield: false,
    };

    internal sealed class ExileInstruction : EffectComponent
    {
        public override string Id => "tawnos-endures:exile-and-grant-upkeep";
        public override string Describe() => Text;
        public override void Resolve(EffectContext context) => throw new InvalidOperationException("Tawnos Endures requires the Magic resolver.");
    }

    internal sealed class UpkeepInstruction : EffectComponent
    {
        public override string Id => "tawnos-endures:perpetual-growth-and-optional-return";
        public override string Describe() => TriggerText;
        public override void Resolve(EffectContext context) => throw new InvalidOperationException("Tawnos Endures requires the Magic resolver.");
    }
}
