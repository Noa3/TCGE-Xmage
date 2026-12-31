// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public sealed partial class MagicRules
{
    private const string LiegeForest = "magic.gaea-liege.forest", AdditiveStamp = "magic.gaea-liege.prior-land-grant";

    internal static bool HasPrintedAbilities(CardInstance card) => !card.IsFaceDown
        && !SelfAnimation.HasNoAbilities(card)
        && (card.TurnBound.Count == 0 || !card.HasTurnBound(LiegeForest));

    private static long? StampOf(List<TurnBoundEffect> effects, string kind)
    {
        // The newest surviving type-setting effect wins; links from different Lieges expire independently.
        for (var i = effects.Count - 1; i >= 0; --i)
            if (effects[i].Kind == kind) return effects[i].Objects!.Timestamp;
        return null;
    }

    private static long? SavedStamp(MatchSnapshot.SnapshotCard card, string kind) =>
        card.TurnBound.LastOrDefault(effect => effect.Kind == kind)?.Objects?.Timestamp;

    private void ApplyLiegeForest(EffectContext context)
    {
        var source = context.Resolution.Source;
        var target = context.State.Cards.Get(context.Resolution.Targets.Single());
        TurnBoundEffect Stamp(string kind, CardInstanceId origin, CardInstanceId recipient) => new(kind, null, null)
        {
            Objects = new(origin, IncarnationOf(origin), recipient, IncarnationOf(recipient), context.State.LogicalTime),
        };
        // CR 613.7: at each replacement, note which additive effects already existed. An unstamped
        // additive source entered later. On a later replacement its first observation lies between
        // the two resolutions. Nothing is stored in matches that never use this ability.
        foreach (var permanent in context.State.Battlefields)
            if (!permanent.HasTurnBound(AdditiveStamp) && GrantsOf(context.State.Cards.GetDefinition(permanent.Id), permanent.Controller, 0).Any())
                permanent.TurnBound.Add(Stamp(AdditiveStamp, permanent.Id, permanent.Id));
        target.TurnBound.RemoveAll(effect => effect.Kind == LiegeForest && effect.Objects?.Source == source);
        target.TurnBound.Add(Stamp(LiegeForest, source, target.Id));
    }

    private static void RetireLiegeEffects(MatchState state, CardInstance card)
    {
        var source = GaeasLiegeRecipe.IsPrintingId(card.DefinitionId);
        var removed = card.TurnBound.RemoveAll(effect => effect.Kind is LiegeForest or AdditiveStamp);
        if (!source && removed == 0) return;
        var remaining = false;
        foreach (var land in state.Battlefields)
        {
            if (source) land.TurnBound.RemoveAll(effect => effect.Kind == LiegeForest && effect.Objects?.Source == card.Id);
            remaining |= land.HasTurnBound(LiegeForest);
        }
        if (!remaining)
            foreach (var permanent in state.Battlefields) permanent.TurnBound.RemoveAll(effect => effect.Kind == AdditiveStamp);
    }

    private void RelockLiegeTarget(AbilityInstanceId ability, CardInstanceId target, long incarnation)
    {
        var key = CounterSourceStackKey(ability);
        if (_counterSources.TryGetValue(key, out var binding) && binding.Liege is { } liege)
            _counterSources[key] = binding with { Liege = liege with { Target = target, TargetIncarnation = incarnation } };
    }

    private static bool HasValidLiegeTarget(MatchSnapshot.SnapshotState state, MatchSnapshot.SnapshotStackEntry entry,
        ResolutionSerializer.PlainResolution saved, LiegeActivation binding) =>
        saved.Targets is [var target] && target == binding.Target && target.IsValid && target.Value < state.NextCardId
        && state.ModuleCounters.TryGetValue(AuraTargetLockKey(saved.Id, 0), out var incarnation) && incarnation == binding.TargetIncarnation
        && incarnation <= state.ModuleCounters.GetValueOrDefault(AuraIncarnationKey(target))
        && !state.ModuleCounters.ContainsKey(AuraTargetLockKey(saved.Id, 1)) && SavedTriggerSourcePlacementMatches(state, target.Value)
        && !state.PendingPayments.Any(payment => payment.ResolutionId == entry.Ability);

    private bool TryValidateLiegeEffects(MatchSnapshot.SnapshotState state, out string? error)
    {
        error = "The Magic snapshot contains an invalid source-linked land type effect.";
        bool hasGrantStamp = false, hasForest = false;
        foreach (var card in state.Cards)
        {
            if (card.TurnBound is null) return false;
            if (card.TurnBound.Count == 0) continue;
            HashSet<(string Kind, CardInstanceId Source)>? seen = null;
            long lastForest = -1;
            foreach (var effect in card.TurnBound)
            {
                if (effect is null) return false;
                if (effect.Kind is not (LiegeForest or AdditiveStamp))
                {
                    if (effect.Objects is not null) return false;
                    continue;
                }
                if (effect.Objects is not { } link || effect.Keyword is not null || effect.ExpiresOnTurn is not null
                    || link.Timestamp < 0 || link.Timestamp > state.LogicalTime || link.Target.Value != card.Id
                    || !(seen ??= []).Add((effect.Kind, link.Source)) || !LiveObject(card, link.Target, link.TargetIncarnation)
                    || (_pool.Find(card.DefinitionId) ?? _pool.RuntimeTokenDefinitionOf(card.DefinitionId)) is not { } target) return false;
                if (effect.Kind == AdditiveStamp)
                {
                    if (link.Source != link.Target || link.SourceIncarnation != link.TargetIncarnation
                        || !GrantsOf(target, card.Controller, 0).Any()) return false;
                    hasGrantStamp = true;
                    continue;
                }
                if (!target.HasType(MagicCardTypes.Land) || link.Timestamp <= lastForest
                    || state.Cards.Where(candidate => candidate.Id == link.Source.Value).ToArray() is not [var source]
                    || !LiveObject(source, link.Source, link.SourceIncarnation) || !GaeasLiegeRecipe.IsPrintingId(source.DefinitionId)
                    || _pool.Find(source.DefinitionId) is not { } printed || !GaeasLiegeRecipe.Accept(_pool, printed)) return false;
                hasForest = true;
                lastForest = link.Timestamp;
            }
        }
        if (hasGrantStamp && !hasForest) return false;
        error = null;
        return true;

        bool LiveObject(MatchSnapshot.SnapshotCard obj, CardInstanceId id, long incarnation) => id.IsValid && id.Value < state.NextCardId
            && obj.Zone == ZoneId.Battlefield && state.Players.Any(p => p.Id == obj.Owner.Value && !p.HasLost)
            && state.Players.Any(p => p.Id == obj.Controller.Value && !p.HasLost) && SavedTriggerSourcePlacementMatches(state, id.Value)
            && state.ModuleCounters.GetValueOrDefault(AuraIncarnationKey(id)) == incarnation;
    }
}
