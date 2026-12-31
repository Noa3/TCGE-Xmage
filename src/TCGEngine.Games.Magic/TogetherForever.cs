// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "{1}: Choose target creature with a counter on it. When that creature dies this turn, return that
/// card to its owner's hand." (Together Forever): the activation marks the target for this turn (the
/// ExileIfDies pattern); MagicRules returns a marked creature from its graveyard to its owner's hand
/// as it dies, before death triggers are collected around it.
/// </summary>
internal sealed class MarkReturnOnDeathEffect : EffectComponent
{
    internal const string Kind = "magic.together-forever-return";

    public override string Id => "mark-return-on-death";
    public override string Describe() => "when that creature dies this turn, return that card to its owner's hand";

    public override void Resolve(EffectContext context)
    {
        if (context.TargetOrNull(0) is not { Zone.Kind: ZoneKind.Battlefield } target) return;
        target.TurnBound.Add(new TurnBoundEffect(Kind, null, context.State.TurnNumber));
    }

    /// <summary>Returns a marked creature that just died to its owner's hand.</summary>
    internal static void ReturnMarked(MatchState state, IEffectRuntime runtime, CardInstanceId card)
    {
        if (state.Cards.TryGet(card) is not { } departed) return;
        if (!departed.TurnBound.Any(effect => effect.Kind == Kind && effect.ExpiresOnTurn == state.TurnNumber)) return;
        departed.TurnBound.RemoveAll(effect => effect.Kind == Kind);
        if (departed.Zone.Kind != ZoneKind.Graveyard) return;
        runtime.MoveCard(card, ZoneId.Of(ZoneKind.Hand, departed.Owner));
        runtime.Log($"{MagicCardNames.Name(state, departed)} returns to its owner's hand (Together Forever).");
    }
}

/// <summary>
/// "gains \"When this creature dies, return it to the battlefield tapped under its owner's
/// control.\"" (Abnormal Endurance, Supernatural Stamina): the pump marks the target; after
/// the state-based round that kills it, the marked dead creature returns to the battlefield
/// tapped under its owner's control (ReturnStampedDead).
/// </summary>
internal sealed class MarkReturnToBattlefieldTappedOnDeathEffect : EffectComponent
{
    internal const string Kind = "magic.death-return-tapped";

    public override string Id => "mark-return-to-battlefield-tapped-on-death";
    public override string Describe() => "when this creature dies this turn, return it to the battlefield tapped under its owner's control";

    public override void Resolve(EffectContext context)
    {
        if (context.TargetOrNull(0) is not { Zone.Kind: ZoneKind.Battlefield } target) return;
        target.TurnBound.Add(new TurnBoundEffect(Kind, null, context.State.TurnNumber));
    }

    /// <summary>
    /// Returns every marked creature that died this turn from its owner's graveyard to the
    /// battlefield tapped. Runs after the SBA round that killed them (ApplyStateBasedActions):
    /// returning inside the zone-change hook would put the card back on the battlefield while
    /// the creature round still expects its planned destruction to have moved it, and the
    /// synthetic-trigger alternative would not survive a snapshot restore.
    /// </summary>
    internal static void ReturnStampedDead(MatchState state, IEffectRuntime runtime, List<string> applied)
    {
        foreach (var dead in state.Cards.All()
                     .Where(card => card.Zone.Kind == ZoneKind.Graveyard
                         && card.TurnBound.Any(effect => effect.Kind == Kind && effect.ExpiresOnTurn == state.TurnNumber))
                     .ToArray())
        {
            dead.TurnBound.RemoveAll(effect => effect.Kind == Kind);
            dead.Controller = dead.Owner;
            runtime.MoveCardToBattlefieldTapped(dead.Id);
            var line = $"{MagicCardNames.Name(state, dead)} returns to the battlefield tapped.";
            applied.Add(line);
            runtime.Log(line);
        }
    }
}

/// <summary>
/// "gains \"When this creature dies, return it to the battlefield under its owner's control.\"":
/// the untapped twin of <see cref="MarkReturnToBattlefieldTappedOnDeathEffect"/> (Demonic Gifts).
/// </summary>
internal sealed class MarkReturnToBattlefieldOnDeathEffect : EffectComponent
{
    internal const string Kind = "magic.death-return";

    public override string Id => "mark-return-to-battlefield-on-death";
    public override string Describe() => "when this creature dies this turn, return it to the battlefield under its owner's control";

    public override void Resolve(EffectContext context)
    {
        if (context.TargetOrNull(0) is not { Zone.Kind: ZoneKind.Battlefield } target) return;
        target.TurnBound.Add(new TurnBoundEffect(Kind, null, context.State.TurnNumber));
    }

    /// <summary>Returns every marked creature that died this turn from its owner's graveyard to
    /// the battlefield untapped; runs beside the tapped variant in the SBA round.</summary>
    internal static void ReturnStampedDead(MatchState state, IEffectRuntime runtime, List<string> applied)
    {
        foreach (var dead in state.Cards.All()
                     .Where(card => card.Zone.Kind == ZoneKind.Graveyard
                         && card.TurnBound.Any(effect => effect.Kind == Kind && effect.ExpiresOnTurn == state.TurnNumber))
                     .ToArray())
        {
            dead.TurnBound.RemoveAll(effect => effect.Kind == Kind);
            dead.Controller = dead.Owner;
            runtime.MoveCard(dead.Id, ZoneId.Battlefield);
            var line = $"{MagicCardNames.Name(state, dead)} returns to the battlefield.";
            applied.Add(line);
            runtime.Log(line);
        }
    }
}

/// <summary>
/// "gains \"When this creature dies, return it to the battlefield under its owner's control and
/// suspect it.\"" (Presumed Dead): the untapped return, suspected on arrival.
/// </summary>
internal sealed class MarkReturnSuspectedOnDeathEffect : EffectComponent
{
    internal const string Kind = "magic.death-return-suspected";

    public override string Id => "mark-return-suspected-on-death";
    public override string Describe() =>
        "when this creature dies this turn, return it to the battlefield under its owner's control and suspect it";

    public override void Resolve(EffectContext context)
    {
        if (context.TargetOrNull(0) is not { Zone.Kind: ZoneKind.Battlefield } target) return;
        target.TurnBound.Add(new TurnBoundEffect(Kind, null, context.State.TurnNumber));
    }

    internal static void ReturnStampedDead(MatchState state, IEffectRuntime runtime, List<string> applied)
    {
        foreach (var dead in state.Cards.All()
                     .Where(card => card.Zone.Kind == ZoneKind.Graveyard
                         && card.TurnBound.Any(effect => effect.Kind == Kind && effect.ExpiresOnTurn == state.TurnNumber))
                     .ToArray())
        {
            dead.TurnBound.RemoveAll(effect => effect.Kind == Kind);
            dead.Controller = dead.Owner;
            runtime.MoveCard(dead.Id, ZoneId.Battlefield);
            if (state.Cards.TryGet(dead.Id) is { } returned) Suspect.SuspectIt(returned);
            var line = $"{MagicCardNames.Name(state, dead)} returns to the battlefield suspected.";
            applied.Add(line);
            runtime.Log(line);
        }
    }
}

/// <summary>
/// "gains \"When this creature dies, return it to the battlefield tapped under its owner's
/// control and you create a Treasure token.\"" (Fake Your Own Death): the tapped return plus a
/// Treasure for the creature's controller, recorded in the stamp's keyword slot at grant time.
/// </summary>
internal sealed class MarkReturnTappedTreasureOnDeathEffect : EffectComponent
{
    internal const string Kind = "magic.death-return-tapped-treasure";

    public override string Id => "mark-return-tapped-treasure-on-death";
    public override string Describe() =>
        "when this creature dies this turn, return it to the battlefield tapped under its owner's control and you create a Treasure token";

    public override void Resolve(EffectContext context)
    {
        if (context.TargetOrNull(0) is not { Zone.Kind: ZoneKind.Battlefield } target) return;
        target.TurnBound.Add(new TurnBoundEffect(Kind,
            target.Controller.Value.ToString(System.Globalization.CultureInfo.InvariantCulture), context.State.TurnNumber));
    }

    internal static void ReturnStampedDead(MatchState state, IEffectRuntime runtime, List<string> applied)
    {
        foreach (var dead in state.Cards.All()
                     .Where(card => card.Zone.Kind == ZoneKind.Graveyard
                         && card.TurnBound.Any(effect => effect.Kind == Kind && effect.ExpiresOnTurn == state.TurnNumber))
                     .ToArray())
        {
            var stamp = dead.TurnBound.First(effect => effect.Kind == Kind && effect.ExpiresOnTurn == state.TurnNumber);
            dead.TurnBound.RemoveAll(effect => effect.Kind == Kind);
            var treasurePlayer = int.TryParse(stamp.Keyword, System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture, out var seat)
                ? new PlayerId(seat) : dead.Controller;
            dead.Controller = dead.Owner;
            runtime.MoveCardToBattlefieldTapped(dead.Id);
            runtime.CreateToken(TreasureSpellRecipe.Treasure.DefinitionId, treasurePlayer, ZoneId.Battlefield);
            var line = $"{MagicCardNames.Name(state, dead)} returns to the battlefield tapped, and {treasurePlayer} creates a Treasure token.";
            applied.Add(line);
            runtime.Log(line);
        }
    }
}
