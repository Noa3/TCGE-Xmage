// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class HowlFromBeyondRecipe
{
    private const string Name = "Howl from Beyond";
    private const string SpellSuffix = ":spell";
    private const string Cost = "{X}{B}";
    private const string Text = "Target creature gets +X/+0 until end of turn.";
    private static readonly MagicManaCost BaseCost = new(new MagicMana.ManaCost(0, [MagicColors.Black]));
    private static readonly XPowerEffect Effect = new();

    private static readonly IReadOnlyDictionary<string, (string Edition, string Slot)> Printings =
        new Dictionary<string, (string, string)>(StringComparer.Ordinal)
        {
            ["howl-from-beyond|limited-edition-alpha"] = ("Limited Edition Alpha", "20"),
            ["howl-from-beyond|limited-edition-beta"] = ("Limited Edition Beta", "20"),
            ["howl-from-beyond|unlimited-edition"] = ("Unlimited Edition", "20"),
            ["howl-from-beyond|revised-edition"] = ("Revised Edition", "22"),
            ["howl-from-beyond|fourth-edition"] = ("Fourth Edition", "25"),
            ["howl-from-beyond|fifth-edition"] = ("Fifth Edition", "30"),
            ["howl-from-beyond|classic-sixth-edition"] = ("Classic Sixth Edition", "138"),
            ["howl-from-beyond|seventh-edition"] = ("Seventh Edition", "142"),
            ["howl-from-beyond|ice-age"] = ("Ice Age", "20"),
            ["howl-from-beyond|masters-edition-iv"] = ("Masters Edition IV", "87"),
        };

    internal static bool IsCandidate(CardDefinition card) => card.Name == Name
        && Printings.Values.Any(row => row.Edition == card.SetCode);
    internal static bool IsKnownPrinting(string id) => Printings.ContainsKey(id);
    internal static bool IsSpellId(string id) => id.EndsWith(SpellSuffix, StringComparison.Ordinal)
        && IsKnownPrinting(id[..^SpellSuffix.Length]);
    private static bool MatchesPrinting(string name, string id, string? edition, string? slot) =>
        name == Name && Printings.TryGetValue(id, out var row) && (edition, slot) == row;

    internal static bool ReadsOracle(XmageCard card) =>
        MatchesPrinting(card.Name, card.Id, card.SetName, card.CollectorNumber)
        && card.Rarity == "C" && card.ManaCost == Cost && card.Types is [MagicCardTypes.Instant]
        && card.Rules is [Text] && card.OracleText == Text && card.Power.Length == 0 && card.Toughness.Length == 0 && card.Loyalty is null;

    internal static bool Matches(CardDefinition card) =>
        MatchesPrinting(card.Name, card.Id, card.SetCode, card.CollectorNumber)
        && card.Rarity == "C" && card.PrintedManaCost == Cost && card.ManaValue == 0 && card.ManaColors is ["Black"]
        && card.Types is [MagicCardTypes.Instant] && card.OracleText == Text && card.RulesText == Text
        && card.Costs is [MagicManaCost cost] && IsBasePrice(cost.Cost) && card.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 }
        && !card.Extra.ContainsKey("printedPower") && !card.Extra.ContainsKey("printedToughness")
        && card.Abilities.Count == 0 && card.Keywords.Count == 0;

    internal static ActivatedAbility? ReadSpell(CardDefinition card) => Matches(card)
        ? new(card.Id + SpellSuffix, "Cast " + Name, [BaseCost], [MagicTargets.Creature], [Effect], Text) : null;

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => Matches(card)
        && pool.GetTiming(card) == CardTiming.Instant && IsBasePrice(pool.GetManaCost(card))
        && pool.GetTargetSpecs(card) is [var target] && ReferenceEquals(target, MagicTargets.Creature)
        && pool.SpellEntryOf(card.Id) is { } spell && spell.Id == card.Id + SpellSuffix
        && IsProgram(spell) && pool.GetAbilities(card).Count == 0;

    internal static bool IsProgram(ICardAbility? ability) => ability is ActivatedAbility
        { Id: var id, Text: Text, Costs: [MagicManaCost cost], Targets: [var target], Effects: [var effect],
            IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0 }
        && IsSpellId(id) && IsBasePrice(cost.Cost) && ReferenceEquals(target, MagicTargets.Creature) && ReferenceEquals(effect, Effect);

    private static bool IsBasePrice(MagicMana.ManaCost cost) => cost is { Value: 0, Colors: [MagicColors.Black] };

    private sealed class XPowerEffect : EffectComponent
    {
        private static readonly XValue AnnouncedX = new();
        public override string Id => "stats:+x/+0-until-end-of-turn";
        public override string Describe() => Text;
        public override void Resolve(EffectContext context) =>
            new ModifyStatsEffect(AnnouncedX.Amount(context.State, context.Resolution), 0, "until end of turn").Resolve(context);
    }
}
