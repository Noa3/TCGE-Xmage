// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class SwampCountManaRecipe
{
    internal const string Magus = "Magus of the Coffers";
    private const string Stronghold = "Cabal Stronghold";
    private const string ScaledSuffix = ":tap_swamp_count_mana";
    private const string FreeSuffix = ":tap_mana";
    private static readonly MagicColors[] Black = [MagicColors.Black];
    private const string MagusPrice = "{4}{B}";

    internal static bool Knows(string name) => name is "Cabal Coffers" or Stronghold or Magus;

    private static bool TryRead(string name, IReadOnlyList<string> types, string oracle,
        out string paid, out string? free)
    {
        paid = string.Empty; free = null;
        if (!Knows(name) || (name == Magus ? types is not [MagicCardTypes.Creature, "Human Wizard"]
                : types is not [MagicCardTypes.Land])) return false;
        if (name != Stronghold)
        {
            if (oracle is not ("{2}, {T}: Add {B} for each Swamp you control." or "{2}, {tap}: Add {B} for each Swamp you control.")) return false;
            paid = oracle;
            return true;
        }
        if (oracle.Split('$', StringSplitOptions.TrimEntries) is not [var colorless, var scalable]) return false;
        var tap = colorless switch { "{T}: Add {C}." => "{T}", "{t}: Add {C}." => "{t}", _ => null };
        if (tap is null || scalable != "{3}, " + tap + ": Add {B} for each basic Swamp you control.") return false;
        paid = scalable; free = colorless;
        return true;
    }

    internal static OracleInterpreter.Result Read(XmageCard card)
    {
        var magus = card.Name == Magus;
        if (card.ManaCost != (magus ? MagusPrice : "") || card.Power != (magus ? "4" : "")
            || card.Toughness != (magus ? "4" : "") || card.Loyalty is not null
            || !TryRead(card.Name, card.Types, card.OracleText, out var paid, out var free))
            return new OracleInterpreter.Result([], [card.OracleText], []);
        var scaled = new ActivatedAbility(card.Id + ScaledSuffix,
            paid.Replace("{tap}", "{T}", StringComparison.Ordinal).Replace("{t}", "{T}", StringComparison.Ordinal),
            [new MagicManaCost(new MagicMana.ManaCost(free is null ? 2 : 3, [])), new TapCost()], [],
            [new AddManaPerControlledSwampEffect(free is not null)], paid, isManaAbility: true);
        return new OracleInterpreter.Result(free is null ? [scaled] :
            [new ActivatedAbility(card.Id + FreeSuffix, "Add {C}", [new TapCost()], [],
                [new AddManaEffect(MagicColors.Colorless)], free, isManaAbility: true), scaled], [], []);
    }

    private static bool Matches(CardDefinition card, out string paid, out string? free)
    {
        paid = string.Empty; free = null;
        var magus = card.Name == Magus;
        return card.PrintedManaCost == (magus ? MagusPrice : "") && card.Keywords.Count == 0
            && card.RulesText == card.OracleText && card.Stats.Power == (magus ? 4 : 0) && card.Stats.Toughness == (magus ? 4 : 0)
            && TryRead(card.Name, card.Types, card.OracleText, out paid, out free);
    }

    internal static ICardAbility? ReadSpell(CardDefinition card, MagicMana.ManaCost? cost) => card.Name == Magus
        && Matches(card, out _, out _)
        ? new ActivatedAbility(card.Id + ":spell", "Cast " + Magus,
            [new MagicManaCost(cost ?? new MagicMana.ManaCost(4, Black))], [], [], card.OracleText)
        : null;

    internal static bool Accept(MagicCardPool pool, CardDefinition card)
    {
        if (!Matches(card, out var paid, out var free) || MagicCardPool.StaticEffectsOf(card).Count != 0
            || pool.TargetsEntryOf(card.Id).Count != 0 || pool.GetTargetSpecs(card).Count != 0) return false;
        if (card.Name == Magus)
        {
            if (!ImportedTextCoverage.AcceptSwampCountCreatureCast(pool, card)) return false;
        }
        else if (card.ManaValue != 0 || card.ManaColors.Count != 0 || card.Costs.Count != 0
            || pool.CostsEntryOf(card.Id).Count != 0 || card.Stats.Extra.Count != 0 || pool.SpellEntryOf(card.Id) is not null) return false;

        var registered = pool.GetAbilities(card);
        if (free is null)
            return registered is [ActivatedAbility scaled] && MatchesScaled(scaled, card, paid, basicsOnly: false);
        return registered is [ActivatedAbility colorless, ActivatedAbility paidMana]
            && MatchesTapMana(colorless, card.Id + FreeSuffix, free) && colorless.Costs is [TapCost]
            && colorless.Effects is [AddManaEffect { Color: MagicColors.Colorless, Amount: 1 }]
            && MatchesScaled(paidMana, card, paid, basicsOnly: true);
    }

    private static bool MatchesScaled(ActivatedAbility ability, CardDefinition card, string text, bool basicsOnly) =>
        MatchesTapMana(ability, card.Id + ScaledSuffix, text)
        && ability.Costs is [MagicManaCost mana, TapCost] && mana.Cost.Value == (basicsOnly ? 3 : 2) && mana.Cost.Colors.Count == 0
        && ability.Effects is [AddManaPerControlledSwampEffect effect] && effect.BasicOnly == basicsOnly;

    private static bool MatchesTapMana(ActivatedAbility ability, string id, string text) =>
        ability.Id == id && ability.Text == text && ability.IsManaAbility && ability.CanActivateOnSelf
        && ability.Targets.Count == 0 && ability.Activation.Count == 0;
}

internal sealed class AddManaPerControlledSwampEffect(bool basicOnly) : EffectComponent
{
    internal bool BasicOnly => basicOnly;
    public override string Id => basicOnly ? "mana-per-basic-swamp" : "mana-per-swamp";
    public override string Describe() => basicOnly ? "add {B} for each basic Swamp you control" : "add {B} for each Swamp you control";

    internal int Amount(MatchState state, PlayerId controller) =>
        MagicRules.CountCurrentLands(state, controller, MagicBasicLands.Swamp, basicOnly);

    public override void Resolve(EffectContext context)
    {
        var amount = Amount(context.State, context.Controller);
        if (amount > 0) new AddManaEffect(MagicColors.Black, amount).Resolve(context);
    }
}

internal static partial class ImportedTextCoverage
{
    internal static bool AcceptSwampCountCreatureCast(MagicCardPool pool, CardDefinition definition) =>
        pool.SpellEntryOf(definition.Id) is ActivatedAbility spell && spell.Id == definition.Id + ":spell"
        && spell.Text == definition.OracleText && !spell.IsManaAbility && spell.Activation.Count == 0
        && spell.Targets.Count == 0 && spell.Effects.Count == 0 && PriceMatches(pool, definition, spell, 4, [MagicColors.Black]);
}
