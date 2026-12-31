// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Players can't untap more than one land during their untap steps." (Winter Orb): a static descriptor
/// effect (the BloodMoonStatics pattern) consulted by MagicRules.UntapAll. Which one land untaps is not
/// asked: the first tapped land in battlefield order untaps (documented deviation, CR 502.3 choice).
/// </summary>
internal static class WinterOrbStatics
{
    internal const string Line = "Players can't untap more than one land during their untap steps.";

    internal sealed class WinterOrbEffect : IEffect
    {
        public string Id => "static:winter-orb";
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

    internal static bool Accept(MagicCardPool pool, CardDefinition definition) => Matches(definition)
        && MagicCardPool.StaticEffectsOf(definition) is [WinterOrbEffect]
        && pool.GetAbilities(definition).Count == 0 && pool.GetTargetSpecs(definition).Count == 0
        && pool.SpellEntryOf(definition.Id) is ActivatedAbility
            { IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0, Targets.Count: 0, Effects.Count: 0 } spell
        && spell.Text == definition.OracleText;

    internal static bool IsActiveSource(MatchState state, CardInstance source) =>
        MagicRules.HasPrintedAbilities(source) && state.TryGetPlayer(source.Controller, out var controller) && !controller.HasLost
        && MagicCardPool.StaticEffectsOf(state.Cards.GetDefinition(source.Id)).Any(effect => effect is WinterOrbEffect);
}
