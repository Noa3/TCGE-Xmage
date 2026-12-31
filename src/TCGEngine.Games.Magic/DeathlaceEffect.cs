// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Target spell or permanent becomes &lt;color&gt;." (the lace cycle: Deathlace,
/// Thoughtlace, Chaoslace, Lifelace, Purelace): the object's colors are
/// replaced by the named color for as long as it is a spell or permanent —
/// a tag on the card, read by MagicRules.CurrentColorSymbols. Printed mana
/// symbols are unchanged (CR 202.2 colors still derive from the cost only
/// where nothing replaced them).
/// </summary>
internal static class BecomeColorStatics
{
    internal const string TagPrefix = "magic.becomes-color:";
    internal const string TurnBoundKind = "magic.becomes-color-turn";

    internal static string? ColorOf(CardInstance card) =>
        // A turn-bound "becomes <color> until end of turn" is the newest color statement and
        // expires at cleanup with the other TurnBound entries (ExpireTurnBoundEffects).
        card.TurnBound.LastOrDefault(entry => entry.Kind == TurnBoundKind).Keyword
        ?? card.Tags.FirstOrDefault(tag => tag.StartsWith(TagPrefix, StringComparison.Ordinal))?[TagPrefix.Length..];

    internal static void Stamp(CardInstance card, string colorName)
    {
        card.Tags.RemoveWhere(tag => tag.StartsWith(TagPrefix, StringComparison.Ordinal));
        card.Tags.Add(TagPrefix + colorName);
    }

    internal static void StampUntilEndOfTurn(CardInstance card, string colorName, int expiresOnTurn)
    {
        card.TurnBound.RemoveAll(entry => entry.Kind == TurnBoundKind);
        card.TurnBound.Add(new TurnBoundEffect(TurnBoundKind, colorName, expiresOnTurn));
    }
}

internal sealed class BecomeColorEffect(string colorName) : EffectComponent
{
    internal string ColorName { get; } = colorName;

    public override string Id => $"becomes-color:{ColorName}";
    public override string Describe() => $"target spell or permanent becomes {ColorName}";

    public override void Resolve(EffectContext context)
    {
        CardInstance? card = null;
        if (context.StackTargetOrNull(0) is { Kind: StackItemKind.Spell, Countered: false } entry)
            card = context.State.Cards.TryGet(entry.SourceCard);
        else if (context.TargetOrNull(0) is { Zone.Kind: ZoneKind.Battlefield } target)
            card = target;
        if (card is null)
        {
            context.Log("That spell or permanent is no longer legal.");
            return;
        }
        BecomeColorStatics.Stamp(card, ColorName);
        context.Log(FormattableString.Invariant($"{MagicCardNames.Name(context, card)} becomes {ColorName}."));
    }
}
