// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class AlphaAnthemRecipe
{
    private const string Edition = "Limited Edition Alpha";
    private enum Recipients { ControlledUntapped, AllBlack, AllWhite }
    private sealed record Program(string Id, string LegacySlot, string Text, string PrintedCost,
        MagicMana.ManaCost Cost, AnthemEffect Effect, string? Rarity = null);

    private static readonly Program Castle = new("castle|limited-edition-alpha", "193",
        "Untapped creatures you control get +0/+2.", "{3}{W}", new(3, [MagicColors.White]), new(Recipients.ControlledUntapped));
    private static readonly Program BadMoon = new("bad-moon|limited-edition-alpha", "2",
        "Black creatures get +1/+1.", "{1}{B}", new(1, [MagicColors.Black]), new(Recipients.AllBlack));
    private static readonly Program Crusade = new("crusade|limited-edition-alpha", "200",
        "White creatures get +1/+1.", "{W}{W}", new(0, [MagicColors.White, MagicColors.White]), new(Recipients.AllWhite));

    private static readonly IReadOnlyDictionary<(string Name, string Edition), Program> Reprints = BuildReprints();

    internal static bool IsCandidate(string name, string edition) => ForPrinting(name, edition) is not null;

    private static Program? ForPrinting(string name, string edition) => edition == Edition ? name switch
    {
        "Castle" => Castle,
        "Bad Moon" => BadMoon,
        "Crusade" => Crusade,
        _ => null,
    } : Reprints.GetValueOrDefault((name, edition));

    private static Dictionary<(string Name, string Edition), Program> BuildReprints()
    {
        var result = new Dictionary<(string, string), Program>();
        void Add(string name, Program template, string rarity, params (string Edition, string Slot)[] printings)
        {
            foreach (var (edition, slot) in printings)
                result.Add((name, edition), template with
                {
                    Id = XmageCard.Slug(name) + "|" + XmageCard.Slug(edition), LegacySlot = slot, Rarity = rarity,
                });
        }

        Add("Castle", Castle, "U", ("Limited Edition Beta", "194"), ("Unlimited Edition", "193"),
            ("Revised Edition", "192"), ("Fourth Edition", "262"), ("Fifth Edition", "291"),
            ("Classic Sixth Edition", "6"), ("Seventh Edition", "5"));
        Add("Bad Moon", BadMoon, "R", ("Limited Edition Beta", "2"), ("Unlimited Edition", "2"),
            ("Revised Edition", "2"), ("Fourth Edition", "4"), ("Fifth Edition", "4"),
            ("Duel Decks: Garruk vs. Liliana", "48"), ("Duel Decks Anthology: Garruk vs. Liliana", "48"),
            ("Commander 2014", "135"));
        Add("Bad Moon", BadMoon, "Special", ("Time Spiral Timeshifted", "38"));
        Add("Crusade", Crusade, "R", ("Limited Edition Beta", "202"), ("Unlimited Edition", "201"),
            ("Revised Edition", "199"), ("Fourth Edition", "270"), ("Fifth Edition", "298"),
            ("Classic Sixth Edition", "13"), ("Masters Edition", "6"), ("Duel Decks: Elspeth vs. Tezzeret", "27"));
        Add("Crusade", Crusade, "Special", ("Super Series", "4"));
        return result;
    }

    private static Program? Match(CardDefinition card)
    {
        // Legacy slots can differ from physical collector numbers. Keep the bundled IDs.
        if (ForPrinting(card.Name, card.SetCode) is not { } program || card.Id != program.Id
            || card.CollectorNumber != program.LegacySlot || card.PrintedManaCost != program.PrintedCost
            || (program.Rarity is not null && card.Rarity != program.Rarity)
            || card.OracleText != program.Text || card.RulesText != program.Text
            || card.Types is not [MagicCardTypes.Enchantment] || card.Keywords.Count != 0 || card.Abilities.Count != 0
            || card.Stats is not { Power: 0, Toughness: 0, Extra.Count: 0 } || card.ManaValue != program.Cost.Value
            || !card.ManaColors.SequenceEqual(program.Cost.Colors.Select(color => color.ToString())))
            return null;
        return program;
    }

    internal static MagicMana.ManaCost? VerifiedPrice(CardDefinition card) => Match(card)?.Cost;

    internal static bool MatchesEffect(CardDefinition card, IReadOnlyList<IEffect> effects) =>
        Match(card) is { } program && effects is [AnthemEffect effect] && effect.Selection == program.Effect.Selection;

    internal static ICardAbility? ReadSpell(CardDefinition card, MagicMana.ManaCost? cost)
    {
        if (Match(card) is not { } program || (cost is { } actual
            && (actual.Value != program.Cost.Value || !actual.Colors.SequenceEqual(program.Cost.Colors))))
            return null;
        return new ActivatedAbility(card.Id + ":spell", "Cast " + card.Name, [new MagicManaCost(program.Cost)],
            [], [program.Effect], program.Text);
    }

    internal static int BoardBonusFor(MatchState state, CardInstanceId creature, bool toughness)
    {
        if (state.Cards.TryGet(creature) is not { Zone.Kind: ZoneKind.Battlefield } recipient
            || !MagicRules.HasCurrentType(state, creature, MagicCardTypes.Creature))
            return 0;

        var bonus = 0;
        bool? isBlack = null, isWhite = null;
        foreach (var source in state.Battlefields)
        {
            if (source.IsFaceDown) continue;
            var definition = state.Cards.GetDefinition(source.Id);
            if (!IsCandidate(definition.Name, definition.SetCode)
                || MagicCardPool.StaticEffectsOf(definition) is not [AnthemEffect effect])
                continue;

            bonus += effect.Selection switch
            {
                Recipients.ControlledUntapped when toughness && !recipient.IsTapped && source.Controller == recipient.Controller => 2,
                Recipients.AllBlack when (isBlack ??= MagicRules.HasCurrentColor(state, creature, "black")) => 1,
                Recipients.AllWhite when (isWhite ??= MagicRules.HasCurrentColor(state, creature, "white")) => 1,
                _ => 0,
            };
        }
        return bonus;
    }

    private sealed class AnthemEffect(Recipients selection) : EffectComponent
    {
        internal Recipients Selection { get; } = selection;
        public override string Id => Selection switch
        {
            Recipients.ControlledUntapped => "controller_untapped_creature_anthem:0:2",
            Recipients.AllBlack => "black_creature_anthem:1:1",
            Recipients.AllWhite => "white_creature_anthem:1:1",
            _ => throw new InvalidOperationException("Unknown Alpha anthem selection."),
        };
        public override string Describe() => Selection switch
        {
            Recipients.ControlledUntapped => Castle.Text,
            Recipients.AllBlack => BadMoon.Text,
            Recipients.AllWhite => Crusade.Text,
            _ => throw new InvalidOperationException("Unknown Alpha anthem selection."),
        };

        // The live battlefield determines recipients; resolution must not stamp lasting modifiers.
        public override void Resolve(EffectContext context) { }
    }
}
