// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class BerserkRecipe
{
    internal const string Name = "Berserk";
    internal const string Printing = "berserk|limited-edition-alpha";
    private const string Edition = "Limited Edition Alpha";
    private const string Cost = "{G}";
    private const string CastText = "Cast Berserk only before the combat damage step.";
    private const string BoostText = "Target creature gains trample and gets +X/+0 until end of turn, where X is its power.";
    internal const string TriggerText = "At the beginning of the next end step, destroy that creature if it attacked this turn.";
    private const string Text = CastText + "$" + BoostText + " " + TriggerText;
    internal const string TriggerId = Printing + ":next-end-step-destroy";
    private static readonly MagicMana.ManaCost Price = new(0, [MagicColors.Green]);

    // Reserve Alpha lookalikes even if the printing row lost its rules text. Other editions
    // retain their existing importer classification until they get independently verified.
    internal static bool IsAlphaCandidate(CardDefinition card) => card.Name == Name && card.SetCode == Edition;

    // Official lea:185 occupies legacy slot 94 in the bundled catalogue.
    private static bool Matches(string id, string name, string edition, string slot, string? cost, string text) =>
        (id, name, edition, slot, cost, text) == (Printing, Name, Edition, "94", Cost, Text);

    internal static OracleInterpreter.Result? Read(XmageCard card) =>
        Matches(card.Id, card.Name, card.SetName, card.CollectorNumber, card.ManaCost, card.OracleText)
        && card.Types is [MagicCardTypes.Instant] && card.Power.Length == 0 && card.Toughness.Length == 0 && card.Loyalty is null
        ? new([], [], []) : null;

    private static bool Matches(CardDefinition card) =>
        Matches(card.Id, card.Name, card.SetCode, card.CollectorNumber, card.PrintedManaCost, card.OracleText)
        && card.RulesText == Text && card.Types is [MagicCardTypes.Instant] && card.ManaValue == 0 && card.ManaColors is ["Green"]
        && card.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 } && card.Keywords.Count == 0 && card.Abilities.Count == 0;

    internal static ActivatedAbility? ReadSpell(CardDefinition card, MagicMana.ManaCost? price) =>
        Matches(card) && (price is not { } actual || actual.Value == 0 && actual.Colors.SequenceEqual(Price.Colors))
            ? new(Printing + ":spell", Name, [new MagicManaCost(Price)], [MagicTargets.Creature], [new BoostInstruction()], Text)
            : null;

    internal static bool IsSpell(ICardAbility ability) => ability.Id == Printing + ":spell" && ability.Effects is [BoostInstruction];
    internal static bool IsTrigger(ICardAbility ability) => ability.Id == TriggerId && ability is TriggeredAbility
    {
        Trigger: TriggerType.OnTurnEnd, Step: nameof(MagicPhase.End), Text: TriggerText, NeedsOnBattlefield: false,
        Conditions.Count: 0, Costs.Count: 0, Targets.Count: 0, Effects: [DestroyInstruction],
    };

    internal static bool SupportsTrigger(CardDefinition card, TriggeredAbility ability) => Matches(card) && IsTrigger(ability);
    internal static TriggeredAbility Trigger() => new(TriggerId, Name, TriggerType.OnTurnEnd, [], [], [new DestroyInstruction()],
        TriggerText, needsOnBattlefield: false, step: nameof(MagicPhase.End));

    // The resolver has access to original battlefield incarnations and declaration history.
    internal sealed class BoostInstruction : EffectComponent
    {
        public override string Id => "berserk:boost-and-schedule-destruction";
        public override string Describe() => BoostText + " " + TriggerText;
        public override void Resolve(EffectContext context) => throw new InvalidOperationException("Berserk requires the Magic resolver.");
    }

    internal sealed class DestroyInstruction : EffectComponent
    {
        public override string Id => "berserk:destroy-if-attacked";
        public override string Describe() => "Destroy that permanent if it attacked this turn.";
        public override void Resolve(EffectContext context) => throw new InvalidOperationException("Berserk requires the Magic resolver.");
    }

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => ImportedTextCoverage.AcceptBerserk(pool, card);
    internal static bool MatchesRegisteredSpell(CardDefinition card, ICardAbility ability) => Matches(card) && IsSpell(ability)
        && ability is ActivatedAbility { IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0, Text: Text }
        && ability.Targets is [var target] && ReferenceEquals(target, MagicTargets.Creature);
}

internal static partial class ImportedTextCoverage
{
    internal static bool AcceptBerserk(MagicCardPool pool, CardDefinition card) =>
        pool.SpellEntryOf(card.Id) is ActivatedAbility spell && BerserkRecipe.MatchesRegisteredSpell(card, spell)
        && pool.GetAbilities(card).Count == 0 && MagicCardPool.StaticEffectsOf(card).Count == 0
        && pool.GetTargetSpecs(card) is [var target] && ReferenceEquals(target, MagicTargets.Creature)
        && PriceMatches(pool, card, spell, 0, [MagicColors.Green]);
}
