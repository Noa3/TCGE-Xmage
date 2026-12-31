// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class ControllerAnthemRecipe
{
    private const string Text = "Creatures you control get +1/+1.";
    private const string AttackingText = "Attacking creatures you control get +1/+0.";
    private const string DrawnText = "Creatures you control get +X/+X, where X is the number of cards you've drawn this turn.";
    private static readonly MagicMana.ManaCost GloriousCost = new(1, [MagicColors.White, MagicColors.White]);
    private static readonly MagicMana.ManaCost GaeasCost = new(1, [MagicColors.Green, MagicColors.Green]);
    private static readonly MagicMana.ManaCost ChampionsCost = new(0, [MagicColors.Green, MagicColors.White]);
    private static readonly MagicMana.ManaCost GoblinCost = new(1, [MagicColors.Red]);
    private static readonly MagicMana.ManaCost OrcishCost = new(3, [MagicColors.Red]);

    internal static bool Knows(string name) =>
        name is "Glorious Anthem" or "Gaea's Anthem" or "Anthem of Champions" or "Knowledge Is Power" || AttackingOnly(name);

    private static bool AttackingOnly(string name) => name is "Goblin Oriflamme" or "Orcish Oriflamme";

    private static bool DrawnCount(string name) => name == "Knowledge Is Power";

    internal static bool MatchesEffect(CardDefinition card, IReadOnlyList<IEffect> effects) =>
        effects is [ControllerCreatureAnthemEffect effect] && effect.AttackingOnly == AttackingOnly(card.Name)
        && effect.DrawnCount == DrawnCount(card.Name);

    internal static MagicMana.ManaCost? VerifiedPrice(CardDefinition card)
    {
        var text = AttackingOnly(card.Name) ? AttackingText : DrawnCount(card.Name) ? DrawnText : Text;
        if (card.OracleText != text || card.RulesText != text || card.Types is not [MagicCardTypes.Enchantment]
            || card.Keywords.Count != 0 || card.Abilities.Count != 0
            || card.Stats is not { Power: 0, Toughness: 0, Extra.Count: 0 })
            return null;

        // Exact XMage printing identities; repeated name/set pairs use the importer’s variant IDs.
        var suffix = (card.Name, card.SetCode, card.CollectorNumber) switch
        {
            ("Glorious Anthem", "Eighth Edition", "20") or ("Glorious Anthem", "Ninth Edition", "16")
                or ("Glorious Anthem", "Seventh Edition" or "Tenth Edition", "17")
                or ("Glorious Anthem", "Urza's Saga", "15") or ("Glorious Anthem", "Super Series", "16")
                or ("Glorious Anthem", "Core Set 2021", "21")
                or ("Gaea's Anthem", "Planar Chaos", "147") or ("Gaea's Anthem", "Modern Masters 2017", "127")
                or ("Anthem of Champions", "Foundations", "116") or ("Anthem of Champions", "Marvel Universe", "85")
                or ("Goblin Oriflamme", "Modern Horizons", "130") or ("Goblin Oriflamme", "Jumpstart 2022", "543")
                or ("Goblin Oriflamme", "Foundations", "539")
                or ("Orcish Oriflamme", "Classic Sixth Edition", "197") or ("Orcish Oriflamme", "Fifth Edition", "257")
                or ("Orcish Oriflamme", "Fourth Edition", "233") or ("Orcish Oriflamme", "Limited Edition Alpha", "167")
                or ("Orcish Oriflamme", "Limited Edition Beta" or "Revised Edition", "168")
                or ("Orcish Oriflamme", "Seventh Edition" or "Starter 2000", "206")
                or ("Orcish Oriflamme", "Unlimited Edition", "167") or ("Orcish Oriflamme", "Eternal Masters", "140")
                or ("Knowledge Is Power", "Murders at Karlov Manor Commander", "42") => "",
            ("Glorious Anthem", "Super Series", "25") or ("Glorious Anthem", "Core Set 2021", "341") => "#1",
            ("Glorious Anthem", "Super Series", "31") => "#2",
            _ => null,
        };
        if (suffix is null || card.Id != XmageCard.Slug(card.Name) + "|" + XmageCard.Slug(card.SetCode!) + suffix)
            return null;

        var (printed, price) = card.Name switch
        {
            "Glorious Anthem" => ("{1}{W}{W}", GloriousCost),
            "Gaea's Anthem" => ("{1}{G}{G}", GaeasCost),
            "Goblin Oriflamme" => ("{1}{R}", GoblinCost),
            "Orcish Oriflamme" => ("{3}{R}", OrcishCost),
            "Knowledge Is Power" => ("{3}{W}{U}", new MagicMana.ManaCost(3, [MagicColors.White, MagicColors.Blue])),
            _ => ("{G}{W}", ChampionsCost),
        };
        return card.PrintedManaCost == printed && card.ManaValue == price.Value
            && card.ManaColors.SequenceEqual(price.Colors.Select(color => color.ToString()))
            ? price : null;
    }

    internal static ICardAbility? ReadSpell(CardDefinition card, MagicMana.ManaCost? cost)
    {
        if (VerifiedPrice(card) is not { } price
            || (cost is { } actual && (actual.Value != price.Value || !actual.Colors.SequenceEqual(price.Colors))))
            return null;

        return new ActivatedAbility(card.Id + ":spell", "Cast " + card.Name, [new MagicManaCost(price)],
            [], [new ControllerCreatureAnthemEffect(AttackingOnly(card.Name), DrawnCount(card.Name))], card.OracleText);
    }
}
