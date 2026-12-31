// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>The Ice Age cycle adds counters instead of spending or sacrificing the land.</summary>
internal static class IceAgeDepletionLandRecipe
{
    internal const string ManaSuffix = ":tap_ice_age_depletion_mana";
    internal const string UpkeepSuffix = ":depletion_upkeep";
    private static readonly IReadOnlyDictionary<string, (MagicColors First, MagicColors Second)> Pairs =
        new Dictionary<string, (MagicColors, MagicColors)>(StringComparer.Ordinal)
        {
            ["Land Cap"] = (MagicColors.White, MagicColors.Blue),
            ["Lava Tubes"] = (MagicColors.Black, MagicColors.Red),
            ["River Delta"] = (MagicColors.Blue, MagicColors.Black),
            ["Timberline Ridge"] = (MagicColors.Red, MagicColors.Green),
            ["Veldt"] = (MagicColors.Green, MagicColors.White),
        };

    internal static bool Knows(string name) => Pairs.ContainsKey(name);

    private static bool TryRead(string name, IReadOnlyList<string> types, string oracle,
        out (MagicColors First, MagicColors Second) pair, out string upkeep, out string mana)
    {
        upkeep = mana = string.Empty;
        if (!Pairs.TryGetValue(name, out pair) || types is not [MagicCardTypes.Land]) return false;
        if (oracle.Split('$', StringSplitOptions.TrimEntries) is not [var untap, var removal, var activation]) return false;
        var production = $": Add {{{pair.First.Letter()}}} or {{{pair.Second.Letter()}}}. Put a depletion counter on ";
        var legacy = untap == $"{name} doesn't untap during your untap step if it has a depletion counter on it."
            && removal == $"At the beginning of your upkeep, remove a depletion counter from {name}."
            && activation == "{tap}" + production + name + ".";
        var modern = untap == "This land doesn't untap during your untap step if it has a depletion counter on it."
            && removal == "At the beginning of your upkeep, remove a depletion counter from this land."
            && activation == "{T}" + production + "this land.";
        if (!legacy && !modern) return false;
        upkeep = removal; mana = activation;
        return true;
    }

    internal static OracleInterpreter.Result Read(XmageCard card)
    {
        if (card.ManaCost.Length != 0 || card.Power.Length != 0 || card.Toughness.Length != 0 || card.Loyalty is not null
            || !TryRead(card.Name, card.Types, card.OracleText, out var pair, out var upkeep, out var mana))
            return new OracleInterpreter.Result([], [card.OracleText], []);
        return new OracleInterpreter.Result([
            new TriggeredAbility(card.Id + UpkeepSuffix, card.Name, TriggerType.OnTurnStart, [], [],
                [new RemoveDepletionFromSourceEffect()], upkeep, needsOnBattlefield: true, step: nameof(MagicPhase.Upkeep)),
            new ActivatedAbility(card.Id + ManaSuffix, "Add mana", [new TapCost()], [],
                [new AddIceAgeDepletionManaEffect(pair.First, pair.Second)], mana, isManaAbility: true)
        ], [], []);
    }

    internal static bool SupportsUpkeep(CardDefinition card, TriggeredAbility ability) =>
        TryRead(card.Name, card.Types, card.OracleText, out _, out var upkeep, out _)
        && MatchesUpkeep(card, ability, upkeep);

    private static bool MatchesUpkeep(CardDefinition card, TriggeredAbility ability, string upkeep) =>
        ability.Id == card.Id + UpkeepSuffix && ability.Name == card.Name && ability.Text == upkeep
        && ability.Trigger == TriggerType.OnTurnStart && ability.Step == nameof(MagicPhase.Upkeep)
        && ability.NeedsOnBattlefield && ability.Costs.Count == 0 && ability.Targets.Count == 0
        && ability.Conditions.Count == 0 && ability.Effects is [RemoveDepletionFromSourceEffect];

    internal static bool Accept(MagicCardPool pool, CardDefinition card) =>
        card.PrintedManaCost == string.Empty && card.ManaValue == 0 && card.Costs.Count == 0
        && card.ManaColors.Count == 0 && card.Keywords.Count == 0 && card.RulesText == card.OracleText
        && card.Stats.Power == 0 && card.Stats.Toughness == 0 && card.Stats.Extra.Count == 0
        && TryRead(card.Name, card.Types, card.OracleText, out var pair, out var upkeep, out var manaText)
        && MagicCardPool.StaticEffectsOf(card).Count == 0 && pool.CostsEntryOf(card.Id).Count == 0
        && pool.TargetsEntryOf(card.Id).Count == 0 && pool.GetTargetSpecs(card).Count == 0 && pool.SpellEntryOf(card.Id) is null
        && pool.GetAbilities(card) is [TriggeredAbility trigger, ActivatedAbility mana] && MatchesUpkeep(card, trigger, upkeep)
        && mana.Id == card.Id + ManaSuffix && mana.Text == manaText && mana.IsManaAbility && mana.CanActivateOnSelf
        && mana.Costs is [TapCost] && mana.Targets.Count == 0 && mana.Activation.Count == 0
        && mana.Effects is [AddIceAgeDepletionManaEffect effect] && effect.First == pair.First && effect.Second == pair.Second;
}

internal sealed class AddIceAgeDepletionManaEffect(MagicColors first, MagicColors second) : EffectComponent
{
    internal MagicColors First => first;
    internal MagicColors Second => second;
    public override string Id => "add-ice-age-depletion-mana";
    public override string Describe() => $"add {First} or {Second} mana, then put a depletion counter on the source";

    public override void Resolve(EffectContext context)
    {
        var choice = context.ChosenModeOrEmpty(0);
        var color = choice.Equals(First.ToString(), StringComparison.OrdinalIgnoreCase) || choice.Equals(First.Letter().ToString(), StringComparison.OrdinalIgnoreCase)
            ? First : choice.Equals(Second.ToString(), StringComparison.OrdinalIgnoreCase) || choice.Equals(Second.Letter().ToString(), StringComparison.OrdinalIgnoreCase)
            ? Second : throw new InvalidOperationException("The depletion activation has no valid mana color.");
        new AddManaEffect(color).Resolve(context);
        context.Runtime.AddCounter(context.Resolution.Source, DepletionLandRecipe.CounterType, 1);
    }
}

internal sealed class RemoveDepletionFromSourceEffect : EffectComponent
{
    public override string Id => "remove-depletion-from-source";
    public override string Describe() => "remove one depletion counter from the source";

    public override void Resolve(EffectContext context)
    {
        // The source-incarnation gate has already compared the saved trigger's source.
        var source = context.State.Cards.Get(context.Resolution.Source);
        var counter = DepletionLandRecipe.PayableCounter(source);
        if (counter is null) return;
        counter.Add(-1);
        if (counter.Amount == 0) source.Counters.Remove(counter);
    }
}
