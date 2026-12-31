// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Reveal cards from the top of your library until you reveal an artifact card. Put that card into
/// your hand and the rest on the bottom of your library in a random order." (Artificer Class level 2):
/// reveal from the top until the kind matches, take the match, bottom the rest shuffled.
/// </summary>
internal sealed class RevealUntilKindToHandEffect(string kind) : EffectComponent
{
    internal string Kind { get; } = kind;

    public override string Id => $"reveal-until-kind:{Kind}";

    public override string Describe() => $"reveal cards from the top of your library until you reveal a {Kind} card; put that card into your hand, the rest on the bottom in random order";

    public override void Resolve(EffectContext context)
    {
        var player = context.Controller;
        var matches = TopCardsPickEffect.KindMatcher(Kind);
        if (matches is null) return;
        var library = context.State.Zone(ZoneId.Of(ZoneKind.Library, player)).Order
            .Select(id => context.State.Cards.Get(id)).ToArray();
        var revealed = new List<CardInstance>();
        CardInstance? found = null;
        foreach (var card in library)
        {
            revealed.Add(card);
            if (matches(context.State.Cards.GetDefinition(card.Id))) { found = card; break; }
        }
        if (revealed.Count == 0) return;
        context.Log($"{player} reveals {string.Join(", ", revealed.Select(card => context.State.Cards.GetDefinition(card.Id).Name))}.");
        if (found is not null)
            context.Runtime.MoveCard(found.Id, ZoneId.Of(ZoneKind.Hand, found.Owner));
        var rest = revealed.Where(card => found is null || card.Id != found.Id).ToArray();
        // Random order on the bottom (CR 701.18): shuffle the rest with the match stream, then bottom them.
        for (var i = rest.Length - 1; i > 0; i--)
        {
            var j = context.Runtime.Rng.NextUnbiasedInt(i + 1);
            (rest[i], rest[j]) = (rest[j], rest[i]);
        }
        foreach (var card in rest) context.Runtime.PutLibraryCardOnBottom(card.Id);
    }
}
