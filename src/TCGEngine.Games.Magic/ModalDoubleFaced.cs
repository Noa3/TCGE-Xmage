// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Modal double-faced cards with a land back face (CR 712, Kabira Takedown // Kabira Plateau). The catalogue prints each
/// face as its own row under one set and collector number; the card in a deck is its front face. Its owner may instead
/// play the back face as their land drop (<c>ChosenModes = ["magic.back-face"]</c>): the permanent then shows the back
/// face's definition until it leaves the battlefield, when it turns back to the front (CR 712.8a).
/// </summary>
internal static class ModalDoubleFaced
{
    internal const string BackChoice = "magic.back-face";

    internal static bool IsBackChosen(IReadOnlyList<string>? choices) => choices is [BackChoice];

    /// <summary>Whether this row is either face of a modal double-faced card with a land back.</summary>
    internal static bool IsFace(string name, string? set, string? number) =>
        BundledMagicCatalogue.LandBackPair(set, number) is { } pair && (pair.Front == name || pair.Back == name);
}

public sealed partial class MagicCardPool
{
    private CardDefinition? OtherFace(CardDefinition face, bool wantBack)
    {
        if (BundledMagicCatalogue.LandBackPair(face.SetCode, face.CollectorNumber) is not { } pair
            || (wantBack ? pair.Front : pair.Back) != face.Name || string.IsNullOrEmpty(face.SetCode))
            return null;
        return DefinitionEntry(XmageCard.Slug(wantBack ? pair.Back : pair.Front) + "|" + XmageCard.Slug(face.SetCode));
    }

    private readonly Dictionary<string, CardDefinition?> _playableLandBacks = new(StringComparer.Ordinal);

    /// <summary>The land back face of a modal double-faced front, if that face is itself supported.</summary>
    internal CardDefinition? PlayableLandBackOf(CardDefinition front)
    {
        if (BundledMagicCatalogue.LandBackPair(front.SetCode, front.CollectorNumber) is not { } pair || pair.Front != front.Name) return null;
        lock (_playableLandBacks)
            if (_playableLandBacks.TryGetValue(front.Id, out var known)) return known;
        var back = OtherFace(front, wantBack: true) is { } face
            && DeckAuditor.ClassifyFace(this, face) is CardSupport.Supported or CardSupport.Vanilla ? face : null;
        lock (_playableLandBacks) _playableLandBacks[front.Id] = back;
        return back;
    }

    /// <summary>The front face a shown land back turns back into, or null when the definition is not such a back.</summary>
    internal CardDefinition? FrontFaceOf(CardDefinition back) => OtherFace(back, wantBack: false) ?? TransformFrontOf(back) ?? FlipFrontOf(back);
}

public sealed partial class MagicRules
{
    // The back faces of modal double-faced cards in hand, played as lands.
    private IEnumerable<LegalAction> GetLandBackActions(MatchState state, PlayerId player)
    {
        foreach (var id in state.Zone(ZoneId.Of(ZoneKind.Hand, player)).Order.ToArray())
        {
            if (_pool.PlayableLandBackOf(state.Cards.GetDefinition(id)) is not { } back) continue;
            var play = new PlayCardAction { Player = player, Card = id, ChosenModes = [ModalDoubleFaced.BackChoice] };
            if (Validate(state, play).Accepted) yield return new LegalAction(play, "Play land", back.Name);
        }
    }

    // CR 712.8a: a double-faced card that is not on the battlefield or the stack has only its front face's characteristics.
    private void TurnBackToFront(MatchState state, CardInstanceId id, ZoneId to)
    {
        if (to.Kind is ZoneKind.Battlefield or ZoneKind.Stack || state.Cards.TryGet(id) is not { } card) return;
        if (_pool.FrontFaceOf(state.Cards.GetDefinition(id)) is { } front) card.ShowFace(front.Id);
    }
}
