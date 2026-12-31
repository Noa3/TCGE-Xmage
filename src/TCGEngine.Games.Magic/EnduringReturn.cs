// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// The self-return sentences that ask whether the permanent was a creature as it left:
/// "When ~ dies, if it was a creature, return it to the battlefield under its owner's control.
/// It's an enchantment." (the Enduring cycle) and Weatherseed Totem's "put into a graveyard
/// from the battlefield, if it was a creature, return this card to its owner's hand."
/// </summary>
/// <remarks>
/// The "dies" wording already limits collection to a creature's death (MagicRules.CommanderReturns
/// only collects an own-death trigger after a creature died), so the returned permanent - now an
/// enchantment and no longer a creature - does not come back a second time. The "put into a
/// graveyard" wording does not, so Weatherseed Totem carries an intervening-if gate that reads the
/// noncreature stamp recorded as the permanent left.
/// </remarks>
internal static partial class EnduringReturn
{
    /// <summary>The returned permanent is an enchantment and nothing else (CR 613.3).</summary>
    internal const string ReplacementTag = "magic.enduring-enchantment";

    /// <summary>Tagged on a permanent that left the battlefield as a noncreature ("if it was a creature").</summary>
    internal const string DiedAsNoncreatureTag = "magic.departed-noncreature";

    internal static readonly IReadOnlyList<string> Types = [MagicCardTypes.Enchantment];

    [GeneratedRegex(@"\Aif it was a creature, return it to the battlefield under its owner's control\. it's an enchantment\.\z",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex EnduringBody();

    [GeneratedRegex(@"\Aif it was a creature, return this card to its owner's hand\.\z",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex TotemBody();

    internal static IReadOnlyList<IEffect>? Read(string body, string cardName)
    {
        var text = body.Trim();
        if (EnduringBody().IsMatch(text)) return [new ReturnDiedAsEnchantmentEffect()];
        if (TotemBody().IsMatch(text) && InterveningIfGate.Read("it was a creature", cardName) is { } gate)
            return [gate, new ReturnSourceToHandEffect()];
        return null;
    }
}

/// <summary>
/// "Return it to the battlefield under its owner's control. It's an enchantment.": the dead card
/// comes back as an enchantment, not as the creature it was (EnduringReturn.ReplacementTag makes
/// the type change visible to every CurrentTypeSymbols reader).
/// </summary>
internal sealed class ReturnDiedAsEnchantmentEffect : EffectComponent
{
    public override string Id => "return-died-as-enchantment";
    public override string Describe() => "return it to the battlefield under its owner's control; it's an enchantment";

    public override void Resolve(EffectContext context)
    {
        if (context.State.Cards.TryGet(context.Resolution.Source) is not { Zone.Kind: ZoneKind.Graveyard } card) return;
        card.Controller = card.Owner;
        card.Tags.Add(EnduringReturn.ReplacementTag);
        context.Runtime.MoveCard(card.Id, ZoneId.Battlefield);
        // A return that did not happen must not leave the type change behind.
        if (card.Zone.Kind != ZoneKind.Battlefield) card.Tags.Remove(EnduringReturn.ReplacementTag);
    }
}
