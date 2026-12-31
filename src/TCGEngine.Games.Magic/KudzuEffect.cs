// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "When enchanted land becomes tapped, destroy it. That land's controller
/// may attach this Aura to a land of their choice." (Kudzu): after the host is
/// destroyed (DestroyAttachedHostEffect first in the program), the destroyed
/// land's controller may choose a land still on the battlefield; Kudzu leaves
/// the graveyard and attaches to it. An older printing says "attaches Kudzu"
/// without the "may"; that text keeps the choice mandatory.
/// </summary>
internal sealed class KudzuReattachChoiceEffect(bool optional) : ResolutionChoiceEffect
{
    internal bool Optional { get; } = optional;

    public override string Id => "kudzu:reattach-to-land";
    public override string Describe() => Optional
        ? "destroy it; that land's controller may attach Kudzu to a land of their choice"
        : "destroy it; that land's controller attaches Kudzu to a land of their choice";

    /// <summary>The program of the trigger's body ("destroy it. That land's controller ..."), or null for any other body.</summary>
    internal static KudzuReattachChoiceEffect? ReadBody(string body, string name) =>
        body == "destroy it. That land's controller may attach this Aura to a land of their choice."
            || body == $"destroy it. That land's controller may attach {name} to a land of their choice." ? new(true)
        : body == $"destroy it. That land's controller attaches {name} to a land of their choice." ? new(false) : null;

    internal override int MinSelections(int options) => Optional ? 0 : 1;

    /// <summary>The destroyed land's last controller answers (CR 603.10a look-back).</summary>
    internal override PlayerId? ChooserOf(MatchState state, AbilityResolution resolution) =>
        resolution.EventController is { Player.IsValid: true } tapped ? tapped.Player : resolution.Controller;

    internal override string Prompt(MatchState state, PlayerId controller) =>
        "Attach Kudzu to a land of your choice.";

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source) =>
        state.Battlefields
            .Where(card => MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Land))
            .OrderBy(card => card.Id.Value)
            .Select(card => new DecisionOption(card.Id.Value.ToString(CultureInfo.InvariantCulture),
                state.Cards.GetDefinition(card.Id).Name, card.Id)).ToArray();

    internal override IReadOnlyList<IEffect> FollowUp(IReadOnlyList<string> selected) =>
        selected.Count == 0 ? [] : [new KudzuAttachEffect(selected[0])];

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected) { }
}

/// <summary>Attaches Kudzu from the graveyard to the chosen land (the reattach choice's follow-up).</summary>
internal sealed class KudzuAttachEffect(string selected) : EffectComponent
{
    internal string Selected { get; } = selected;

    public override string Id => $"kudzu:attach:{Selected}";
    public override string Describe() => "attach Kudzu to that land";

    public override void Resolve(EffectContext context)
    {
        if (!long.TryParse(Selected, NumberStyles.None, CultureInfo.InvariantCulture, out var value)) return;
        var land = new CardInstanceId(value);
        if (context.State.Cards.TryGet(land) is not { Zone.Kind: ZoneKind.Battlefield } target) return;
        if (context.State.Cards.TryGet(context.Resolution.Source) is not { } kudzu) return;
        kudzu.Controller = target.Controller;
        // Attach before any move: an unattached Aura entering the battlefield is
        // put into its owner's graveyard by state-based actions as the move lands.
        // (Still on the battlefield here when the host's destruction has not yet
        // run state-based actions — then attaching in place is the whole move.)
        kudzu.AttachedTo = land;
        if (kudzu.Zone.Kind is not ZoneKind.Battlefield)
            context.Runtime.MoveCard(kudzu.Id, ZoneId.Battlefield);
        context.Log(FormattableString.Invariant($"Kudzu attaches to {context.State.Cards.GetDefinition(land).Name}."));
    }
}
