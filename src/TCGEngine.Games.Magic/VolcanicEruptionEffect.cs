// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Destroy X target Mountains. Volcanic Eruption deals damage to each creature and each
/// player equal to the number of Mountains put into a graveyard this way." (Volcanic
/// Eruption): the target count is the announced X (CR 601.2c: as many as possible when fewer
/// Mountains exist than X), the chosen Mountains are destroyed together, and the damage equals
/// how many of them actually reached a graveyard this way.
/// </summary>
internal static class VolcanicEruptionRecipe
{
    internal const string Text =
        "Destroy X target Mountains. Volcanic Eruption deals damage to each creature and each player equal to the number of Mountains put into a graveyard this way.";

    internal static bool Matches(CardDefinition definition) =>
        string.Join(" ", definition.OracleText.Split('$').Select(field => field.Trim()).Where(field => field.Length > 0)) == Text
        && definition.PrintedManaCost?.Contains("{X}", StringComparison.Ordinal) == true;

    internal static TargetSpec MountainTarget => new("target Mountain",
        (state, _, id) => state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield }
            && MagicRules.HasCurrentType(state, id, MagicCardTypes.Land)
            && MagicRules.HasCurrentSubtype(state, id, "Mountain"));
}

/// <summary>"X target ...": exactly the announced X different legal objects (or as many as exist).</summary>
public sealed class AnnouncedXTargetsSpec(TargetSpec single) : ITargetSpec
{
    internal TargetSpec Single { get; } = single;

    public string Describe() => $"X different: {Single.Describe()}";

    public IReadOnlyList<CardInstanceId> GetLegalTargets(MatchState state, PlayerId chooser) =>
        Single.GetLegalTargets(state, chooser);

    internal bool IsLegalTarget(MatchState state, CardInstanceId id, PlayerId chooser) =>
        Single.IsLegalTarget(state, id, chooser);
}

internal sealed class VolcanicEruptionEffect : EffectComponent
{
    public override string Id => "magic:volcanic-eruption";
    public override string Describe() =>
        "destroy X target Mountains; deal damage equal to the Mountains destroyed to each creature and each player";

    public override void Resolve(EffectContext context)
    {
        var victims = context.Resolution.Targets.Distinct()
            .Where(id => context.State.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield }
                && MagicRules.HasCurrentType(context.State, id, MagicCardTypes.Land)
                && MagicRules.HasCurrentSubtype(context.State, id, "Mountain"))
            .ToArray();
        if (victims.Length > 0)
            context.Runtime.DestroyPermanentsTogether(victims, "Volcanic Eruption");
        var destroyed = victims.Count(id => context.State.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Graveyard });
        if (destroyed == 0) return;
        context.Log(FormattableString.Invariant($"{destroyed} Mountain(s) destroyed; each creature and player takes {destroyed} damage."));
        var creatures = context.State.Battlefields
            .Where(card => MagicRules.HasCurrentType(context.State, card.Id, MagicCardTypes.Creature))
            .Select(card => card.Id)
            .ToArray();
        foreach (var creature in creatures)
            MagicRules.DealSourceDamageToPermanent(context.State, context.Runtime, context.Resolution.Source, creature, destroyed, "Volcanic Eruption");
        foreach (var player in context.State.Players.Where(player => !player.HasLost).Select(player => player.Id).ToArray())
            context.Runtime.DealDamageToPlayer(new PlayerDamage(context.Resolution.Source, context.Controller, player, destroyed));
    }
}

public sealed partial class MagicRules
{
    private ActionResult ValidateAnnouncedXTargets(MatchState state, AnnouncedXTargetsSpec spec,
        IReadOnlyList<CardInstanceId> cards, IReadOnlyList<StackItemId> stack, PlayerId chooser, IReadOnlyList<PlayerId> players)
    {
        if (stack.Count != 0 || players.Count != 0 || cards.Distinct().Count() != cards.Count)
            return ActionResult.Rejected("Choose distinct target Mountains.");
        if (cards.Any(id => state.Cards.TryGet(id) is null || !spec.IsLegalTarget(state, id, chooser)
            || !CanTargetByShroudAndHexproof(state, chooser, id, Teams)))
            return ActionResult.Rejected("A selected Mountain is not a legal target.");
        return ActionResult.AcceptedResult;
    }
}
