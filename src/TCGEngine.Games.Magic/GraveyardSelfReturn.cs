// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Triggered abilities that function from their card's graveyard. CR 113.6k: an ability whose effect moves its own object
/// out of a zone functions only in that zone - unless its trigger condition puts the object into that zone or, for an Aura,
/// names the object it enchants leaving the battlefield. Those look-back triggers stay with the battlefield (and the own-death
/// path); every other trigger carrying a self-return (ReturnSourceFromGraveyardEffect) is collected from the owner's graveyard
/// and never from the battlefield (TriggerEngine.Collect).
/// </summary>
internal static partial class GraveyardSelfReturn
{
    [GeneratedRegex(@"\A(?:return (?<who>.+?) from your graveyard to (?<to>your hand|the battlefield(?<tapped> tapped)?)|put (?<who2>.+?) from your graveyard on top of your library)\z",
        RegexOptions.CultureInvariant)]
    private static partial Regex Body();

    /// <summary>"return ~ from your graveyard to your hand" (the body without its final period), or null.</summary>
    internal static ReturnSourceFromGraveyardEffect? Read(string text, Func<string, bool> isSelf)
    {
        if (Body().Match(text) is not { Success: true } match) return null;
        var who = match.Groups["who"].Success ? match.Groups["who"].Value : match.Groups["who2"].Value;
        if (!isSelf(who) && who != "this card") return null;
        return new ReturnSourceFromGraveyardEffect(!match.Groups["to"].Success ? ReturnSourceFromGraveyardEffect.LibraryTop
            : match.Groups["to"].Value == "your hand" ? ReturnSourceFromGraveyardEffect.Hand
            : match.Groups["tapped"].Success ? ReturnSourceFromGraveyardEffect.BattlefieldTapped : ReturnSourceFromGraveyardEffect.Battlefield);
    }

    private static bool Carries(IEffect effect) => effect switch
    {
        ReturnSourceFromGraveyardEffect => true,
        OptionalTriggerEffect optional => optional.Inner.Any(Carries),
        OptionalPaymentEffect payment => payment.Inner.Any(Carries),
        _ => false,
    };

    /// <summary>Whether the trigger is collected from its card's graveyard instead of the battlefield.</summary>
    internal static bool FunctionsInGraveyard(CardDefinition definition, TriggeredAbility ability)
    {
        if (!ability.Effects.Any(Carries)) return false;
        if (ability.Trigger is not (TriggerType.OnLeavesBattlefield or TriggerType.OnDestroyed)) return true;
        // A look-back trigger about the card itself or what it enchants puts it into the graveyard first (CR 113.6k).
        var head = ability.Text.Split(", ", 2)[0];
        return !(head.Contains("enchanted ", StringComparison.OrdinalIgnoreCase)
            || head.Contains(definition.Name, StringComparison.Ordinal)
            || head.Contains("this creature", StringComparison.OrdinalIgnoreCase) || head.Contains("this card", StringComparison.OrdinalIgnoreCase)
            || head.Contains('~'));
    }
}
