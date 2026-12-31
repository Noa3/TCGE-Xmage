// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Creatures entering the battlefield don't cause abilities to trigger." (Torpor Orb,
/// Hushwing Gryff, Tocatli Honor Guard): a static descriptor effect (the
/// BloodMoonStatics pattern) consulted by MagicRules.CollectEntryTriggers /
/// CollectEntryWatchers. It silences triggered abilities caused by a creature's
/// entry — the creature's own enters-the-battlefield abilities and watchers on
/// creature entry alike — but not entry replacements (enters-with counters) or
/// entries of noncreature permanents.
/// </summary>
internal static class TorporOrbStatics
{
    internal const string Line = "Creatures entering the battlefield don't cause abilities to trigger.";

    internal sealed class TorporEffect : IEffect
    {
        public string Id => "static:torpor-orb";
        public string Describe() => Line;
    }

    internal static bool IsSource(CardDefinition definition) =>
        definition.OracleText.Split('$').Any(field => field.Trim() == Line);

    private static bool Matches(CardDefinition card) =>
        card.OracleText.Split('$') is [var field] && field.Trim() == Line
        && card.Keywords.Count == 0 && card.Stats.Extra.Count == 0;

    internal static ICardAbility? ReadSpell(CardDefinition card, MagicMana.ManaCost? cost) =>
        Matches(card)
            ? new ActivatedAbility(card.Id + ":spell", "Cast " + card.Name,
                [new MagicManaCost(cost ?? new MagicMana.ManaCost(card.ManaValue, Array.Empty<MagicColors>()))], [], [], card.OracleText)
            : null;

    internal static bool Accept(MagicCardPool pool, CardDefinition definition) =>
        MagicCardPool.StaticEffectsOf(definition) is [TorporEffect]
        && pool.GetAbilities(definition).Count == 0 && pool.GetTargetSpecs(definition).Count == 0
        && (Matches(definition)
            && pool.SpellEntryOf(definition.Id) is ActivatedAbility
                { IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0, Targets.Count: 0, Effects.Count: 0 } spell
            && spell.Text == definition.OracleText
            // A creature printing (Hushwing Gryff) whose other fields are printed keywords only.
            || definition.HasType(MagicCardTypes.Creature)
            && definition.OracleText.Split('$').All(field => field.Trim() == Line
                || definition.Keywords.Contains(field.Trim(), StringComparer.OrdinalIgnoreCase)));

    internal static bool IsActiveSource(MatchState state, CardInstance source) =>
        MagicRules.HasPrintedAbilities(source) && state.TryGetPlayer(source.Controller, out var controller) && !controller.HasLost
        && MagicCardPool.StaticEffectsOf(state.Cards.GetDefinition(source.Id)).Any(effect => effect is TorporEffect);

    /// <summary>Whether this arrival's entry-caused abilities are silenced by an active source.</summary>
    internal static bool Suppresses(MatchState state, CardInstance entering) =>
        (entering.IsFaceDown || MagicRules.HasCurrentType(state, entering.Id, MagicCardTypes.Creature))
        && state.Battlefields.Any(source => IsActiveSource(state, source));
}
