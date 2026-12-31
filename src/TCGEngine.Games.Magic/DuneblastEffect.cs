// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Choose up to one creature. Destroy the rest." (Duneblast): the controller names the
/// one creature to spare (or none) while the spell resolves, then every other creature
/// is destroyed.
/// </summary>
internal sealed class DuneblastEffect : ResolutionChoiceEffect
{
    internal const string NoneId = "none";

    public override string Id => "duneblast-spare-one";
    public override string Describe() => "choose up to one creature; destroy the rest";

    internal override string Prompt(MatchState state, PlayerId controller) => "Choose up to one creature to spare.";

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source) =>
        [.. state.Battlefields
            .Where(card => MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Creature))
            .OrderBy(card => card.Id.Value)
            .Select(card => new DecisionOption(card.Id.Value.ToString(CultureInfo.InvariantCulture),
                state.Cards.GetDefinition(card.Id).Name, card.Id)),
         new DecisionOption(NoneId, "Destroy all creatures (choose none)")];

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
    {
        CardInstanceId? spare = selected is [var id] && long.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var value)
            ? new CardInstanceId(value) : null;
        var victims = state.Battlefields
            .Where(card => MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Creature) && card.Id != spare)
            .ToArray();
        foreach (var victim in victims)
            runtime.DestroyPermanent(victim.Id, "Duneblast");
        runtime.Log(FormattableString.Invariant(
            $"Destroy the rest: {victims.Length} permanent(s) destroyed{(spare is { } kept ? $"; {state.Cards.GetDefinition(kept).Name} survives" : "")}."));
    }
}
