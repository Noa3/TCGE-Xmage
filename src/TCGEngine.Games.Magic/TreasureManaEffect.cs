// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Mana produced by sacrificing a Treasure ("{T}, Sacrifice this artifact: Add ... mana of any one
/// color."): like AddAnyManaEffect, but the produced amount is credited to the treasure-mana marker
/// balance, so Alchemist's Talent level 3 can recognise a cast that spent it.
/// </summary>
internal sealed class TreasureManaEffect(int amount = 1) : EffectComponent
{
    internal int Amount { get; } = amount;

    public override string Id => $"treasure-mana:{Amount}";

    public override string Describe() => $"add {(Amount == 1 ? "one" : Amount.ToString(System.Globalization.CultureInfo.InvariantCulture))} mana of any one color";

    public override void Resolve(EffectContext context)
    {
        var colour = AddAnyManaEffect.ParseChosen(context.ChosenModeOrEmpty(0)) ?? MagicColors.White;
        MagicMana.AddProduced(context.State, context.Controller, context.Resolution.Source, colour, Amount, context.Runtime);
        MagicMana.CreditTreasureMana(context.State, context.Controller, Amount, context.Runtime);
        context.Log(Amount == 1
            ? $"{context.Controller} adds {{{colour.Letter()}}} mana."
            : $"{context.Controller} adds {Amount} {{{colour.Letter()}}} mana.");
    }
}
