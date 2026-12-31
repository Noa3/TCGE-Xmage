// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Flip cards (CR 710, Champions of Kamigawa): the card is put into decks and cast as its unflipped half; "flip ~" turns the
/// permanent 180 degrees so that it has the flipped half's name, type line, power, toughness and text (CR 710.2, 710.4). It
/// stays the same object (counters, damage, tapped state and effects stay), and it is unflipped again when it leaves the
/// battlefield (CR 710.5). The flipped half is its catalogue row "Nb" (<see cref="BundledMagicCatalogue.FlipPair"/>), shown
/// through <see cref="CardInstance.ShowFace"/>: the view and snapshots carry the shown definition.
/// </summary>
internal static class FlipCards
{
    internal static bool IsFace(CardDefinition face) => BundledMagicCatalogue.FlipPair(face.SetCode, face.CollectorNumber) is { } pair
        && (pair.Front == face.Name || pair.Back == face.Name);

    internal static bool IsBack(CardDefinition face) =>
        BundledMagicCatalogue.FlipPair(face.SetCode, face.CollectorNumber) is { } pair && pair.Back == face.Name;

    internal static bool IsFront(XmageCard card) =>
        BundledMagicCatalogue.FlipPair(card.SetName, card.CollectorNumber) is { } pair && pair.Front == card.Name;

    /// <summary>The id of the other half of a flip card's half, or null.</summary>
    internal static string? OtherHalfId(CardDefinition face) =>
        string.IsNullOrEmpty(face.SetCode) || BundledMagicCatalogue.FlipPair(face.SetCode, face.CollectorNumber) is not { } pair ? null
            : face.Name == pair.Front ? XmageCard.Slug(pair.Back) + "|" + XmageCard.Slug(face.SetCode)
            : face.Name == pair.Back ? XmageCard.Slug(pair.Front) + "|" + XmageCard.Slug(face.SetCode) : null;

    /// <summary>Whether this permanent shows its flipped half.</summary>
    internal static bool IsFlipped(MatchState state, CardInstance card) => IsBack(state.Cards.GetDefinition(card.Id));

    /// <summary>Flips an unflipped flip-card permanent (CR 701.36: a flipped permanent cannot flip again).</summary>
    internal static bool Flip(MatchState state, CardInstance card, IEffectRuntime runtime)
    {
        if (card.Zone.Kind != ZoneKind.Battlefield || card.IsFaceDown) return false;
        var definition = state.Cards.GetDefinition(card.Id);
        if (BundledMagicCatalogue.FlipPair(definition.SetCode, definition.CollectorNumber) is not { } pair || pair.Front != definition.Name
            || OtherHalfId(definition) is not { } back || !state.Cards.TryGetDefinition(back, out var flipped)) return false;
        card.ShowFace(back);
        runtime.Log($"{definition.Name} flips into {flipped.Name}.");
        return true;
    }

    private const string GraveyardEmptyTail = " If no cards are in that graveyard, flip ";

    /// <summary>
    /// "Exile target card from an opponent's graveyard. If no cards are in that graveyard, flip ~." (Nezumi Graverobber): the
    /// targeted instruction read by the shared single-target reader, then the flip check. Null for any other text.
    /// </summary>
    internal static (IReadOnlyList<ITargetSpec> Targets, IReadOnlyList<IEffect> Effects)? ReadActivation(XmageCard card, string body)
    {
        var text = body.Trim();
        if (!IsFront(card) || !text.EndsWith(GraveyardEmptyTail + card.Name + ".", StringComparison.Ordinal)) return null;
        var head = text[..^(GraveyardEmptyTail.Length + card.Name.Length + 1)].Trim();
        if (!head.Contains("graveyard", StringComparison.Ordinal) || head.Length < 2) return null;
        if (TargetedTriggerBody.Read(char.ToLowerInvariant(head[0]) + head[1..], card.Name) is not { Effects.Count: > 0 } targeted
            || targeted.Effects.Any(effect => effect is OptionalTriggerEffect or TargetedBody)) return null;
        return ([targeted.Spec], [.. targeted.Effects, new FlipIfTargetGraveyardEmptyEffect()]);
    }
}

/// <summary>
/// "If no cards are in that graveyard, flip ~." after an instruction on a target card in a graveyard: "that graveyard" is the
/// graveyard of the target's owner (CR 404.2); when it is empty as this instruction runs, the source flips.
/// </summary>
internal sealed class FlipIfTargetGraveyardEmptyEffect : EffectComponent
{
    public override string Id => "flip-self-if-target-graveyard-empty";
    public override string Describe() => "if no cards are in that graveyard, flip this permanent";

    public override void Resolve(EffectContext ctx)
    {
        if (ctx.Resolution.Targets.Count == 0 || ctx.State.Cards.TryGet(ctx.Resolution.Targets[0]) is not { } target
            || ctx.State.Cards.TryGet(ctx.Resolution.Source) is not { } source) return;
        if (ctx.State.Zone(ZoneId.Of(ZoneKind.Graveyard, target.Owner)).Order.Count > 0) return;
        FlipCards.Flip(ctx.State, source, ctx.Runtime);
    }
}

public sealed partial class MagicCardPool
{
    private readonly Dictionary<string, CardDefinition?> _playableFlipBacks = new(StringComparer.Ordinal);

    /// <summary>The flipped half of a flip card's unflipped half, if that half is itself supported.</summary>
    internal CardDefinition? PlayableFlipBackOf(CardDefinition front)
    {
        if (BundledMagicCatalogue.FlipPair(front.SetCode, front.CollectorNumber) is not { } pair || pair.Front != front.Name) return null;
        lock (_playableFlipBacks)
            if (_playableFlipBacks.TryGetValue(front.Id, out var known)) return known;
        var back = FlipCards.OtherHalfId(front) is { } id && DefinitionEntry(id) is { } half
            && DeckAuditor.ClassifyFace(this, half) is CardSupport.Supported or CardSupport.Vanilla ? half : null;
        lock (_playableFlipBacks) _playableFlipBacks[front.Id] = back;
        return back;
    }

    internal CardDefinition? FlipFrontOf(CardDefinition back) =>
        FlipCards.IsBack(back) && FlipCards.OtherHalfId(back) is { } id ? DefinitionEntry(id) : null;
}
