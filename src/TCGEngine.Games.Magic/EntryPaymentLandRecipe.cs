// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Whole tapped-entry lands with a fixed resolution payment and unrestricted colored mana.</summary>
internal static class EntryPaymentLandRecipe
{
    internal const string TriggerSuffix = ":entry_pay_or_sacrifice";
    private const string Plaza = "Gateway Plaza";
    internal static bool Knows(string name) => name is "Rupture Spire" or "Transguild Promenade" or Plaza;

    private static bool TryRead(string name, IReadOnlyList<string> types, string oracle, out string[] fields)
    {
        fields = [];
        if (!Knows(name) || (name == Plaza ? types is not [MagicCardTypes.Land, "Gate"] : types is not [MagicCardTypes.Land])) return false;
        fields = oracle.Split('$', StringSplitOptions.TrimEntries);
        return fields is [var entry, var trigger, var mana] && LandEntryRules.IsTappedClause(name, types, entry)
            && (trigger == $"When {name} enters the battlefield, sacrifice it unless you pay {{1}}."
                || trigger == "When this land enters, sacrifice it unless you pay {1}.")
            && mana is "{T}: Add one mana of any color." or "{tap}: Add one mana of any color.";
    }

    internal static OracleInterpreter.Result Read(XmageCard card, string text)
    {
        if (card.ManaCost.Length != 0 || card.Power.Length != 0 || card.Toughness.Length != 0 || card.Loyalty is not null
            || !TryRead(card.Name, card.Types, text, out var fields)) return new([], [card.OracleText], []);
        return new([
            new ActivatedAbility(card.Id + ":tap_mana", "Add mana", [new TapCost()], [],
                [new AddAnyManaEffect()], fields[2], isManaAbility: true),
            new TriggeredAbility(card.Id + TriggerSuffix, fields[1][..fields[1].IndexOf(',')], TriggerType.OnEnterBattlefield,
                [], [], [new EntryLandPaymentEffect()], fields[1])
        ], [], []);
    }

    private static bool Matches(CardDefinition definition, out string[] fields)
    {
        fields = [];
        return definition.PrintedManaCost == string.Empty && definition.ManaValue == 0 && definition.Costs.Count == 0
            && definition.ManaColors.Count == 0 && definition.Keywords.Count == 0
            && definition.Stats.Power == 0 && definition.Stats.Toughness == 0 && definition.Stats.Extra.Count == 0
            && definition.RulesText == definition.OracleText
            && TryRead(definition.Name, definition.Types, definition.OracleText, out fields);
    }

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability) => Matches(definition, out var fields)
        && ability.Id == definition.Id + TriggerSuffix && ability.Text == fields[1] && ability.Name == fields[1][..fields[1].IndexOf(',')]
        && ability.Trigger == TriggerType.OnEnterBattlefield && ability.NeedsOnBattlefield && ability.Step.Length == 0
        && ability.Conditions.Count == 0 && ability.Targets.Count == 0 && ability.Costs.Count == 0
        && ability.Effects is [EntryLandPaymentEffect];

    internal static bool Accept(MagicCardPool pool, CardDefinition definition) => Matches(definition, out var fields)
        && MagicCardPool.StaticEffectsOf(definition).Count == 0 && pool.GetTargetSpecs(definition).Count == 0
        && pool.CostsEntryOf(definition.Id).Count == 0 && pool.TargetsEntryOf(definition.Id).Count == 0
        && pool.SpellEntryOf(definition.Id) is null
        && pool.GetAbilities(definition) is [ActivatedAbility mana, TriggeredAbility entry]
        && Supports(definition, entry) && mana.Id == definition.Id + ":tap_mana" && mana.Text == fields[2]
        && mana.IsManaAbility && mana.CanActivateOnSelf && mana.Targets.Count == 0 && mana.Activation.Count == 0
        && mana.Costs is [TapCost] && mana.Effects is [AddAnyManaEffect { Amount: 1 } output]
        && output.Choices.SequenceEqual(AddAnyManaEffect.AllColours);
}

internal sealed class EntryLandPaymentEffect : EffectComponent
{
    internal const string Prefix = "magic.entry-land-payment:";
    internal const string Prompt = "Pay {1}, or sacrifice this land.";
    internal const string DeclineLabel = "Sacrifice this land instead";
    internal static MagicMana.ManaCost Cost { get; } = new(1, Array.Empty<MagicColors>());
    internal static string Key(long ability) => FormattableString.Invariant($"{Prefix}{ability}");
    internal static DecisionOption[] Options(MatchState state, PlayerId payer) =>
        MagicPayment.Options(MagicMana.PaymentOptions(state, payer, Cost))
            .Select(option => option.Id == DecisionOptions.Decline ? option with { Label = DeclineLabel } : option).ToArray();
    public override string Id => "entry-pay-one-or-sacrifice";
    public override string Describe() => "sacrifice this land unless you pay {1}";

    public override void Resolve(EffectContext context)
    {
        var id = context.Runtime.NewDecisionId();
        var resolution = context.Resolution;
        resolution.SuspendForDecision(id);
        context.State.OpenPayment(id, new PendingPayment(context.Controller, 1, Prompt, resolution.Id.Value));
        context.Runtime.CreateDecision(new DecisionRequest(id, context.Controller, DecisionKind.PayMana, Prompt,
            Options(context.State, context.Controller), 1, 1, Key(resolution.Id.Value)));
    }
}
