// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>A mid-body "Then if &lt;condition&gt;, &lt;instructions&gt;" sentence: the inner instructions run only while the state condition holds as this resolves.</summary>
internal sealed class ConditionalClauseEffect(Func<MatchState, CardInstance, bool> holds, IReadOnlyList<IEffect> inner) : EffectComponent
{
    internal Func<MatchState, CardInstance, bool> Holds { get; } = holds;
    internal IReadOnlyList<IEffect> Inner { get; } = inner;

    public override string Id => "conditional-clause:" + string.Join("+", Inner.Select(effect => effect.Id));

    public override string Describe() => "if the condition holds: " + string.Join("; ", Inner.Select(effect => effect.Describe()));

    public override void Resolve(EffectContext context)
    {
        if (context.State.Cards.TryGet(context.Resolution.Source) is not { } source || !Holds(context.State, source)) return;
        foreach (var effect in Inner) EffectExecutor.Execute(effect, context);
    }
}

/// <summary>
/// "You may exile eight cards from your graveyard. If you do, this creature becomes prepared"
/// (Emeritus of Ideation): choose exactly N cards from your graveyard (or decline), exile them,
/// then become prepared.
/// </summary>
internal sealed class ExileFromGraveyardBecomePreparedEffect(int count) : ResolutionChoiceEffect
{
    internal int Count { get; } = count;

    public override string Id => $"exile-{Count}-become-prepared";

    public override string Describe() => $"you may exile {Count} cards from your graveyard; if you do, this creature becomes prepared";

    internal override string Prompt(MatchState state, PlayerId controller) =>
        "Exile cards from your graveyard to become prepared?";

    internal override int MinSelections(int options) => options > Count ? Count : 1;

    internal override int MaxSelections(int options) => options > Count ? Count : 1;

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source)
    {
        var yard = state.Zone(ZoneId.Of(ZoneKind.Graveyard, controller)).Order
            .Select(id => new DecisionOption($"card:{id.Value.ToString(CultureInfo.InvariantCulture)}",
                state.Cards.GetDefinition(id).Name, id))
            .ToArray();
        return yard.Length >= Count ? yard : [new DecisionOption("none", "Do nothing")];
    }

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
    {
        foreach (var choice in selected)
        {
            if (choice == "none") continue;
            var id = CardOf(choice);
            if (state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Graveyard } card)
                runtime.MoveCard(id, ZoneId.Of(ZoneKind.Exile, card.Owner));
        }
    }

    internal override IReadOnlyList<IEffect> FollowUp(IReadOnlyList<string> selected) =>
        selected.Count == Count && selected[0] != "none" ? [new BecomePreparedEffect()] : [];
}

/// <summary>"Target player creates a &lt;token&gt;" (Emeritus of Truce): the token enters under that player's control.</summary>
internal sealed class CreateTokenForPlayerEffect(string tokenDefinitionId, IDynamicValue amount) : EffectComponent, IDeclaresCardDependency
{
    internal string TokenDefinitionId { get; } = tokenDefinitionId;
    internal IDynamicValue Amount { get; } = amount;
    public IEnumerable<string> DefinitionIds { get { yield return TokenDefinitionId; } }

    public override string Id => $"token-for-player:{TokenDefinitionId}";

    public override string Describe() => $"target player creates {TokenDefinitionId} token(s)";

    public override void Resolve(EffectContext context)
    {
        var player = context.Resolution.PlayerTargets.FirstOrDefault();
        if (player == PlayerId.None || !context.State.TryGetPlayer(player, out var seat) || seat.HasLost) return;
        var count = Amount.Amount(context.State, context.Resolution);
        for (var i = 0; i < count; i++)
            context.Runtime.CreateToken(TokenDefinitionId, player, ZoneId.Battlefield);
    }
}

/// <summary>"This creature becomes prepared" (CR 722.2a): the source permanent gains its prepare spell copy in exile.</summary>
internal sealed class BecomePreparedEffect : EffectComponent
{
    public override string Id => "become-prepared";

    public override string Describe() => "this creature becomes prepared";

    public override void Resolve(EffectContext context)
    {
        if (context.State.Cards.TryGet(context.Resolution.Source) is { } source)
            PrepareSpells.BecomePrepared(context.State, context.Runtime, source);
    }
}

/// <summary>
/// Switchgrass Grazer's perpetual grants ("This creature can't block" / "Damage isn't removed
/// from this creature during cleanup steps"): permanent turn-bound marks (no expiry) that
/// MagicRules.CanBlock and the cleanup sweep honour.
/// </summary>
internal static class PerpetualMarks
{
    internal const string CantBlockKind = "magic.perpetual.cant-block";
    internal const string DamageStaysKind = "magic.perpetual.damage-stays";

    internal static bool Has(CardInstance card, string kind) =>
        card.TurnBound.Any(mark => mark.Kind == kind && mark.ExpiresOnTurn is null);

    internal static void Stamp(CardInstance card)
    {
        foreach (var kind in new[] { CantBlockKind, DamageStaysKind })
        {
            var mark = new TurnBoundEffect(kind, null, null);
            if (!card.TurnBound.Contains(mark)) card.TurnBound.Add(mark);
        }
    }
}

/// <summary>
/// "Whenever Switchgrass Grazer attacks, it deals 1 damage to any target. If Switchgrass Grazer
/// is saddled and a creature was dealt damage this way, that creature perpetually gains ..." -
/// the target is chosen as the ability resolves; the perpetual stamp follows in the same resolution.
/// </summary>
internal sealed class PerpetualDamageChoiceEffect : ResolutionChoiceEffect
{
    public override string Id => "perpetual-damage-choice";

    public override string Describe() => "it deals 1 damage to any target; if this creature is saddled and a creature was dealt damage this way, that creature perpetually gains \"This creature can't block\" and \"Damage isn't removed from this creature during cleanup steps\"";

    internal override string Prompt(MatchState state, PlayerId controller) => "Choose a target for 1 damage.";

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source)
    {
        var cards = state.Battlefields
            .Where(card => MagicRules.HasCurrentType(state, card.Id, MagicCardTypes.Creature)
                || MagicRules.HasCurrentType(state, card.Id, "Planeswalker"))
            .OrderBy(card => card.Id.Value)
            .Select(card => new DecisionOption($"card:{card.Id.Value.ToString(CultureInfo.InvariantCulture)}",
                state.Cards.GetDefinition(card.Id).Name, card.Id));
        var players = state.Players.Where(player => !player.HasLost)
            .Select(player => new DecisionOption($"player:{player.Id.Value.ToString(CultureInfo.InvariantCulture)}", player.DisplayName));
        return [.. cards, .. players];
    }

    // The damage is dealt by the follow-up effect, which resolves with the Grazer as its source.
    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
    {
    }

    internal override IReadOnlyList<IEffect> FollowUp(IReadOnlyList<string> selected) =>
        selected.Count == 1 ? [new PerpetualDamageEffect(selected[0])] : [];
}

/// <summary>Deals the Grazer's 1 damage to the chosen target, then stamps the perpetual grants on a damaged creature while the Grazer is saddled.</summary>
internal sealed class PerpetualDamageEffect(string choice) : EffectComponent
{
    internal string Choice { get; } = choice;

    public override string Id => "perpetual-damage:" + Choice;

    public override string Describe() => "it deals 1 damage to any target";

    public override void Resolve(EffectContext context)
    {
        var source = context.Resolution.Source;
        if (Choice.StartsWith("player:", StringComparison.Ordinal))
        {
            if (int.TryParse(Choice.AsSpan("player:".Length), NumberStyles.None, CultureInfo.InvariantCulture, out var value))
                context.Runtime.DealDamageToPlayer(new PlayerDamage(source, context.Controller, new PlayerId(value), 1));
            return;
        }
        var targetId = ResolutionChoiceEffect.CardOf(Choice);
        if (context.State.Cards.TryGet(targetId) is not { Zone.Kind: ZoneKind.Battlefield } target) return;
        MagicRules.DealSourceDamageToPermanent(context.State, context.Runtime, source, targetId, 1, Describe());
        if (!Saddle.IsSaddled(context.State, source)) return;
        if (!MagicRules.HasCurrentType(context.State, targetId, MagicCardTypes.Creature)) return;
        PerpetualMarks.Stamp(target);
        context.Log($"{context.State.Cards.GetDefinition(target.Id).Name} perpetually gains \"This creature can't block\" and \"Damage isn't removed from this creature during cleanup steps.\"");
    }
}
