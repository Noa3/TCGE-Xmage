// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Whole-card admission and cast-time choices for the two targetless modal exile spells.</summary>
internal static class ModalExileSweepRecipe
{
    private const string Artifacts = "artifacts", Creatures = "creatures", Enchantments = "enchantments";
    private const string Planeswalkers = "planeswalkers", Graveyards = "graveyards";
    private const string EvictionLegacy = "Choose one - Exile all artifacts; or exile all creatures; or exile all enchantments; or exile all planeswalkers.";
    private const string EvictionSemicolons = "Choose one &mdash; Exile all artifacts.; Exile all creatures.; Exile all enchantments.; Exile all planeswalkers.";
    private const string EvictionSentences = "Choose one &mdash; Exile all artifacts. Exile all creatures. Exile all enchantments. Exile all planeswalkers.";
    private const string EvictionBullets = "Choose one —$• Exile all artifacts.$• Exile all creatures.$• Exile all enchantments.$• Exile all planeswalkers.";
    private const string EvictionStars = "Choose one --$* Exile all artifacts.$* Exile all creatures.$* Exile all enchantments.$* Exile all planeswalkers.";
    private const string FarewellBullets = "Choose one or more —$• Exile all artifacts.$• Exile all creatures.$• Exile all enchantments.$• Exile all graveyards.";
    private const string FarewellStars = "Choose one or more --$* Exile all artifacts.$* Exile all creatures.$* Exile all enchantments.$* Exile all graveyards.";

    private sealed record Program(string Mana, MagicMana.ManaCost Price, ModalExileSweepEffect Effect,
        (string Set, string Number, string Oracle)[] Printings);

    private static readonly Dictionary<string, Program> Programs = new(StringComparer.Ordinal)
    {
        ["Merciless Eviction"] = new("{4}{W}{B}", new MagicMana.ManaCost(4, [MagicColors.White, MagicColors.Black]),
            new ModalExileSweepEffect(false),
            [("Gatecrash", "177", EvictionLegacy), ("Commander 2016", "211", EvictionSemicolons),
             ("Commander 2017", "179", EvictionSentences), ("Double Masters", "211", EvictionBullets),
             ("Dominaria United Commander", "160", EvictionStars), ("Phyrexia: All Will Be One Commander", "120", EvictionStars)]),
        ["Farewell"] = new("{4}{W}{W}", new MagicMana.ManaCost(4, [MagicColors.White, MagicColors.White]),
            new ModalExileSweepEffect(true),
            [("Kamigawa: Neon Dynasty", "13", FarewellBullets), ("Doctor Who", "207", FarewellStars),
             ("Fallout", "353", FarewellStars), ("Modern Horizons 3 Commander", "170", FarewellStars),
             ("Final Fantasy Commander", "242", FarewellStars)]),
    };

    internal static bool Knows(string name) => Programs.ContainsKey(name);

    private static Program? Match(CardDefinition card) => Programs.TryGetValue(card.Name, out var program)
        && card.Id == XmageCard.Slug(card.Name) + "|" + XmageCard.Slug(card.SetCode)
        && program.Printings.Contains((card.SetCode, card.CollectorNumber, card.OracleText))
        && card.RulesText == card.OracleText && card.Types is [MagicCardTypes.Sorcery] && card.Keywords.Count == 0
        && card.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 }
        && card.PrintedManaCost == program.Mana && card.ManaValue == program.Price.Value
        && card.ManaColors.Count == program.Price.Colors.Count && card.ManaColors.Zip(program.Price.Colors)
            .All(pair => pair.First == pair.Second.ToString() || pair.First == pair.Second.Letter().ToString())
        ? program : null;

    internal static ICardAbility? ReadSpell(CardDefinition card) => Match(card) is { } program
        ? new ActivatedAbility(card.Id + ":spell", "Cast " + card.Name, [new MagicManaCost(program.Price)],
            [], [program.Effect], card.OracleText)
        : null;

    internal static ModalExileSweepEffect? AcceptedEffect(MagicCardPool pool, CardDefinition card) => Match(card) is { } program
        && pool.SpellEntryOf(card.Id) is ActivatedAbility { IsManaAbility: false, Activation.Count: 0, Targets.Count: 0 } spell
        && spell.Id == card.Id + ":spell" && spell.Text == card.OracleText
        && spell.Effects is [var effect] && ReferenceEquals(effect, program.Effect)
        && spell.Costs is [MagicManaCost cost] && SamePrice(cost.Cost, program.Price) && SamePrice(pool.GetManaCost(card), program.Price)
        && pool.GetTargetSpecs(card).Count == 0 && pool.TargetsEntryOf(card.Id).Count == 0
        && pool.GetAbilities(card).Count == 0 && MagicCardPool.StaticEffectsOf(card).Count == 0
        ? program.Effect : null;

    private static bool SamePrice(MagicMana.ManaCost actual, MagicMana.ManaCost expected) =>
        actual.Value == expected.Value && actual.Colors.SequenceEqual(expected.Colors);

    internal sealed class ModalExileSweepEffect(bool chooseMany) : EffectComponent
    {
        private static readonly string[] OneModes = [Artifacts, Creatures, Enchantments, Planeswalkers];
        private static readonly string[] ManyModes = [Artifacts, Creatures, Enchantments, Graveyards];
        private string[] Modes => chooseMany ? ManyModes : OneModes;

        public override string Id => chooseMany ? "modal_exile_choose_one_or_more" : "modal_exile_choose_one";
        public override string Describe() => string.Join("; ", Modes.Select(ModeLabel));

        internal bool Accepts(IReadOnlyList<string>? choices) => choices is { Count: > 0 and <= 4 }
            && (chooseMany || choices.Count == 1) && choices.All(choice => Modes.Contains(choice, StringComparer.Ordinal))
            && choices.Distinct(StringComparer.Ordinal).Count() == choices.Count;

        internal IEnumerable<IReadOnlyList<string>> Selections()
        {
            if (!chooseMany)
            {
                foreach (var mode in Modes) yield return new[] { mode };
                yield break;
            }
            for (var mask = 1; mask < 1 << Modes.Length; mask++)
                yield return Modes.Where((_, index) => (mask & (1 << index)) != 0).ToArray();
        }

        internal string SelectionLabel(IReadOnlyList<string> choices) => string.Join("; ", PrintedOrder(choices).Select(ModeLabel));

        private IEnumerable<string> PrintedOrder(IReadOnlyList<string> choices) =>
            Modes.Where(mode => choices.Contains(mode, StringComparer.Ordinal));

        private static string ModeLabel(string mode) => "Exile all " + mode + ".";

        public override void Resolve(EffectContext ctx)
        {
            var choices = ctx.Resolution.ChosenModes;
            if (!Accepts(choices)) throw new InvalidOperationException("Invalid announced exile modes.");
            // CR 608.2c: separate instructions in printed order, not one union or the submit order.
            foreach (var mode in PrintedOrder(choices))
            {
                if (mode == Graveyards)
                {
                    ctx.Runtime.ExileAllGraveyardsTogether();
                    continue;
                }
                var type = mode switch
                {
                    Artifacts => MagicCardTypes.Artifact, Creatures => MagicCardTypes.Creature,
                    Enchantments => MagicCardTypes.Enchantment, Planeswalkers => MagicCardTypes.Planeswalker,
                    _ => throw new InvalidOperationException("Unknown permanent type for modal exile."),
                };
                var cards = ctx.State.Battlefields.Where(card => MagicRules.HasCurrentType(ctx.State, card.Id, type))
                    .Select(card => card.Id).ToArray();
                ctx.Runtime.ExileCardsTogether(cards);
            }
        }
    }
}
