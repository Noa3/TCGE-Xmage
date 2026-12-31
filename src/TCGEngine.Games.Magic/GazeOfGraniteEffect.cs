// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Destroy each nonland permanent with converted mana cost X or less."
/// (Gaze of Granite): X is announced and paid at cast; on resolution every
/// nonland permanent whose current mana value is at most X is destroyed
/// (regeneration permitted — the sentence does not prohibit it). The
/// announced-X machinery cannot own it (its wrapper probes substitute X into
/// the sentence, which this exact-text reader refuses), so the recipe admits
/// the cost in the shared gates instead.
/// </summary>
internal static class GazeOfGraniteRecipe
{
    internal const string Text = "Destroy each nonland permanent with converted mana cost X or less.";
    internal const string ManaValueText = "Destroy each nonland permanent with mana value X or less.";

    internal static bool Matches(CardDefinition definition) =>
        definition.OracleText.Split('$').Any(field => field.Trim() == Text || field.Trim() == ManaValueText)
        && definition.PrintedManaCost?.Contains("{X}", StringComparison.Ordinal) == true;
}

internal sealed class GazeOfGraniteEffect : EffectComponent
{
    public override string Id => "gaze-of-granite:destroy-at-most-x";
    public override string Describe() => "destroy each nonland permanent with mana value X or less";

    public override void Resolve(EffectContext context)
    {
        if (!XValue.TryRead(context.Resolution.ChosenModes, out var x))
        {
            context.Log("Gaze of Granite has no announced X.");
            return;
        }
        var victims = context.State.Battlefields
            .Where(card => !MagicRules.HasCurrentType(context.State, card.Id, MagicCardTypes.Land)
                && MagicPermanentManaValue.Of(context.State, card) <= x)
            .Select(card => card.Id).ToArray();
        if (victims.Length == 0)
        {
            context.Log("No nonland permanent has mana value X or less.");
            return;
        }
        context.Runtime.DestroyPermanentsTogether(victims, "Gaze of Granite");
        context.Log(FormattableString.Invariant($"{victims.Length} permanent(s) destroyed by Gaze of Granite (mana value {x} or less)."));
    }
}
