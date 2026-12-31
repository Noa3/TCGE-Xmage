// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class ReflectingPoolMana
{
    internal const string Modern = "{T}: Add one mana of any type that a land you control could produce.";
    internal const string Legacy = "{tap}: Add one mana of any type that a land you control could produce.";
    internal static bool CompleteText(string text) => text.Trim() is Modern or Legacy;
    internal static ICardAbility? ReadAbility(XmageCard card)
    {
        if (card.Name != "Reflecting Pool" || card.ManaCost != ""
            || !card.Types.SequenceEqual(new[] { MagicCardTypes.Land }, StringComparer.Ordinal)
            || !CompleteText(card.OracleText)) return null;
        return new ActivatedAbility(card.Id + ":tap_controlled_land_type", "Add controlled-land mana",
            new ICost[] { new TapCost() }, Array.Empty<ITargetSpec>(), new IEffect[] { new AddControlledLandManaTypeEffect() },
            card.OracleText, isManaAbility: true);
    }
}

/// <summary>One currently producible mana type, including colorless but not snow as a separate type.</summary>
public sealed class AddControlledLandManaTypeEffect : EffectComponent
{
    public override string Id => "mana_controlled_land_type";
    public override string Describe() => "add one mana of a type a land you control could produce";
    public override void Resolve(EffectContext ctx)
    {
        var types = MagicRules.ControlledLandManaTypes(ctx.State, ctx.Controller, ctx.Runtime.OpponentsOf)
            ?? throw new InvalidOperationException("Controlled land mana production is not verified.");
        var mode = ctx.ChosenModeOrEmpty(0);
        if (types.Count == 0 && mode.Length == 0)
        { ctx.Log($"{ctx.Controller} produces no mana: controlled lands could produce no mana type."); return; }
        var selected = types.Where(type => mode.Equals(type.ToString(), StringComparison.OrdinalIgnoreCase)
            || mode.Equals(type.Letter().ToString(), StringComparison.OrdinalIgnoreCase)).Select(type => (MagicColors?)type).FirstOrDefault();
        if (selected is not { } chosen) throw new InvalidOperationException("Choose an available controlled-land mana type.");
        MagicMana.Add(ctx.State, ctx.Controller, chosen, 1, ctx.Runtime);
        ctx.Log($"{ctx.Controller} adds {{{chosen.Letter()}}} mana.");
    }
}
