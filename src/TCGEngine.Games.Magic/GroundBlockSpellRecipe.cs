// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class GroundBlockSpellRecipe
{
    private const string Text = "Creatures without flying can't block this turn.";
    private const string LegacyText = "Creature without flying can't block this turn.";
    private static readonly MagicMana.ManaCost Price = new(1, [MagicColors.Red]);

    internal static bool Knows(string name) => name is "Falter" or "Magmatic Chasm" or "Seismic Stomp";

    private static bool Matches(CardDefinition card)
    {
        if (card.PrintedManaCost != "{1}{R}" || card.ManaValue != 1 || card.ManaColors is not ["Red" or "R"]
            || card.Keywords.Count != 0 || card.Stats is not { Power: 0, Toughness: 0, Extra.Count: 0 }
            || card.Extra.ContainsKey("printedPower") || card.Extra.ContainsKey("printedToughness")
            || card.RulesText != card.OracleText || card.Types is not [var type]
            || card.Id != XmageCard.Slug(card.Name) + "|" + XmageCard.Slug(card.SetCode)) return false;

        return (card.Name, card.SetCode, card.CollectorNumber, type, card.OracleText) switch
        {
            ("Falter", "Urza's Saga", "184", MagicCardTypes.Instant, Text) => true,
            ("Falter", "Vintage Masters", "158", MagicCardTypes.Instant, Text) => true,
            // The Dragons of Tarkir Oracle text is plural; XMage has a typo in this one row.
            ("Magmatic Chasm", "Dragons of Tarkir", "148", MagicCardTypes.Sorcery, Text or LegacyText) => true,
            ("Magmatic Chasm", "Shadows over Innistrad", "172", MagicCardTypes.Sorcery, Text) => true,
            ("Seismic Stomp", "Magic 2014", "152", MagicCardTypes.Sorcery, Text) => true,
            ("Seismic Stomp", "Eternal Masters", "146", MagicCardTypes.Sorcery, Text) => true,
            _ => false,
        };
    }

    internal static ICardAbility? ReadSpell(CardDefinition card) => Matches(card)
        ? new ActivatedAbility(card.Id + ":spell", "Cast " + card.Name,
            [new MagicManaCost(Price)], [], [new GroundBlockRestrictionEffect()], Text)
        : null;

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => Matches(card)
        && pool.GetTiming(card) == (card.Name == "Falter" ? CardTiming.Instant : CardTiming.MainPhase)
        && MatchesPrice(pool.GetManaCost(card)) && pool.GetTargetSpecs(card).Count == 0
        && pool.GetAbilities(card).Count == 0 && MagicCardPool.StaticEffectsOf(card).Count == 0
        && pool.SpellEntryOf(card.Id) is ActivatedAbility { IsManaAbility: false, Activation.Count: 0,
            Targets.Count: 0, Costs: [MagicManaCost cost], Effects: [GroundBlockRestrictionEffect] } spell
        && spell.Id == card.Id + ":spell" && spell.Text == Text && MatchesPrice(cost.Cost);

    private static bool MatchesPrice(MagicMana.ManaCost cost) => cost.Value == 1 && cost.Colors is [MagicColors.Red];
}

/// <summary>A rule change for the turn, not a modifier on the creatures present at resolution.</summary>
internal sealed class GroundBlockRestrictionEffect : EffectComponent
{
    private const string TurnKey = "magic.ground-block-restriction.turn";
    public override string Id => "ground_creatures_cannot_block:until_eot";
    public override string Describe() => "creatures without flying can't block this turn";

    public override void Resolve(EffectContext context)
    {
        SetTurn(context.State.Player(context.Controller), context.Runtime, context.State.TurnNumber);
        context.Log("Creatures without flying can't block this turn.");
    }

    // A resolved restriction persists even if its caster leaves; player records remain in the match.
    internal static bool Applies(MatchState state) => state.TurnNumber > 0
        && state.Players.Any(player => player.Resources[TurnKey] == state.TurnNumber);

    internal static void Expire(MatchState state, IEffectRuntime runtime)
    {
        foreach (var player in state.Players)
            if (player.Resources[TurnKey] > 0 && player.Resources[TurnKey] <= state.TurnNumber)
                SetTurn(player, runtime, 0);
    }

    private static void SetTurn(PlayerState player, IEffectRuntime runtime, int turn)
    {
        var before = player.Resources[TurnKey];
        if (before == turn) return;
        player.Resources.Set(TurnKey, turn);
        runtime.Emit(new ResourceChangedEvent(player.Id, TurnKey, before, turn));
    }
}
