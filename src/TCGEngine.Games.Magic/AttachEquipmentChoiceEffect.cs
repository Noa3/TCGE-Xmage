// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Attach target Equipment you control to up to one target creature you control." (Blacksmith's
/// Talent level 2): the Equipment and its new host are two targets, so the pair is chosen as one
/// resolution question (declining attaches nothing), like the power-fight pair.
/// </summary>
internal sealed class AttachEquipmentPairChoiceEffect : ResolutionChoiceEffect
{
    public override string Id => "attach-equipment-pair";

    public override string Describe() => "attach target Equipment you control to up to one target creature you control";

    internal override string Prompt(MatchState state, PlayerId controller) =>
        "Choose an Equipment you control and a creature you control to attach it to, or attach nothing.";

    internal override bool AutoSingle => true;

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source)
    {
        var options = new List<DecisionOption>();
        foreach (var equipment in state.Battlefields
                     .Where(card => card.Controller == controller && !card.IsFaceDown
                         && MagicRules.HasCurrentType(state, card.Id, "Equipment"))
                     .OrderBy(card => card.Id.Value))
            foreach (var host in state.Battlefields
                         .Where(card => card.Controller == controller && card.Id != equipment.Id
                             && MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Creature))
                         .OrderBy(card => card.Id.Value))
                options.Add(new DecisionOption(
                    $"pair:{equipment.Id.Value.ToString(CultureInfo.InvariantCulture)}:{host.Id.Value.ToString(CultureInfo.InvariantCulture)}",
                    $"Attach {state.Cards.GetDefinition(equipment.Id).Name} to {state.Cards.GetDefinition(host.Id).Name}", equipment.Id));
        options.Add(new DecisionOption(DecisionOptions.Decline, "Attach nothing"));
        return options.ToArray();
    }

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
    {
        if (selected is not [var chosen] || !chosen.StartsWith("pair:", StringComparison.Ordinal)) return;
        var parts = chosen.Split(':');
        if (parts.Length != 3
            || !long.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var equipmentId)
            || !long.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out var hostId)) return;
        EquipmentAttachment.AttachByEffect(state, new CardInstanceId(equipmentId), new CardInstanceId(hostId));
    }
}
