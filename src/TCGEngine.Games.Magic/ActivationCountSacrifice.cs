// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "If this ability has been activated four or more times this turn, sacrifice ~ at the beginning of the
/// next end step" (Dragon Whelp): activations of the ability are counted on the source as they are paid
/// (this turn only); on resolution, reaching the threshold tags the source, and the next end step
/// sacrifices tagged permanents before priority (the Blitz pattern in CollectStepTriggers).
/// </summary>
internal sealed class ActivationCountSacrificeEffect(int threshold) : EffectComponent
{
    internal const string Tag = "magic.activation-count-sacrifice";

    internal int Threshold { get; } = threshold;
    public override string Id => $"activation-count-sacrifice:{Threshold}";
    public override string Describe() => "sacrifice this permanent at the beginning of the next end step if this ability has been activated enough times this turn";

    internal static string CountKind(string abilityId) => "magic.activation-count:" + abilityId;

    internal static void Record(MatchState state, CardInstance source, ActivatedAbility ability)
    {
        if (ability.Effects.Any(effect => effect is ActivationCountSacrificeEffect))
            source.TurnBound.Add(new TurnBoundEffect(CountKind(ability.Id), null, state.TurnNumber));
    }

    internal static int Count(MatchState state, CardInstance source, string abilityId) =>
        source.TurnBound.Count(effect => effect.Kind == CountKind(abilityId) && effect.ExpiresOnTurn == state.TurnNumber);

    public override void Resolve(EffectContext context)
    {
        if (context.State.Cards.TryGet(context.Resolution.Source) is not { Zone.Kind: ZoneKind.Battlefield } source) return;
        if (Count(context.State, source, context.Resolution.Ability.Id) < Threshold) return;
        source.Tags.Add(Tag);
        context.Log($"{context.State.Cards.GetDefinition(source.Id).Name} will be sacrificed at the beginning of the next end step.");
    }

    internal static void SacrificeDue(MatchState state, IEffectRuntime runtime)
    {
        // A tagged permanent that left the battlefield some other way is a new object there; drop the stale mark.
        foreach (var card in state.Cards.All().Where(card => card.Tags.Contains(Tag) && card.Zone.Kind != ZoneKind.Battlefield))
            card.Tags.Remove(Tag);
        var due = state.Battlefields.Where(card => card.Tags.Contains(Tag)).Select(card => card.Id).ToArray();
        foreach (var id in due)
            if (state.Cards.TryGet(id) is { } card) card.Tags.Remove(Tag);
        if (due.Length > 0) Sacrifices.Together(runtime, due);
    }
}
