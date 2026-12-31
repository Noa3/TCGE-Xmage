// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    public ActionResult ValidatePlayerTargets(MatchState state, GameAction action)
    {
        var targets = action switch
        {
            PlayCardAction play => play.PlayerTargets,
            ActivateAbilityAction activation => activation.PlayerTargets,
            _ => Array.Empty<PlayerId>(),
        };
        if (targets is null) return ActionResult.Rejected("Player targets must be a list.");
        if (targets.Count == 0) return ActionResult.AcceptedResult;
        var source = action switch { PlayCardAction play => play.Card, ActivateAbilityAction activation => activation.Card, _ => default };
        if (state.Cards.TryGet(source) is null) return ActionResult.Rejected("This action does not support player targets.");
        var definition = state.Cards.GetDefinition(source);
        if (action is PlayCardAction cast)
        {
            var binding = BindSplitCast(definition, cast.ChosenModes, out definition, out _);
            if (!binding.Accepted) return binding;
        }
        var specs = action switch
        {
            PlayCardAction => _pool.GetTargetSpecs(definition),
            // The abilities the permanent has now, granted ones included ("All Slivers have ..."), as activation reads them (CR 113.6).
            ActivateAbilityAction activation => GetCurrentActivatedAbilities(state, state.Cards.Get(source))
                .FirstOrDefault(ability => ability.Id == activation.AbilityId)?.Targets
                ?? _pool.GetActivatedAbilities(definition).FirstOrDefault(ability => ability.Id == activation.AbilityId)?.Targets,
            _ => null,
        };
        // Invigorate's alternative cost names its opponent in this channel; ValidatePlayCard checks it.
        if (action is PlayCardAction invigorate && InvigorateAlt.IsChosen(invigorate.ChosenModes))
            return Validate(state, action);
        // A combined modal program concatenates several specs; any player/damage spec admits the channel,
        // and the full validator below checks each spec against its own channel.
        if (specs is null || !specs.Any(spec => spec is PlayerTargetSpec or AnyNumberPlayerTargetsSpec or DamageTargetSpec
            or DividedDamageTargetSpec or DividedDamageAmongSpec or OneOrTwoDamageTargetsSpec or EvenDivideTargetsSpec))
            return ActionResult.Rejected("This spell or ability does not support player targets.");
        // The complete validator also checks timing, ownership, costs and the three target domains.
        return Validate(state, action);
    }
}
