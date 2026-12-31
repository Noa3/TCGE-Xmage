// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class BraingeyserRecipe
{
    internal const string Name = "Braingeyser";
    internal const string AlphaPrinting = "braingeyser|limited-edition-alpha";
    internal const string AlphaSpellId = AlphaPrinting + SpellSuffix;
    private const string SpellSuffix = ":spell";
    private const string Cost = "{X}{U}{U}";
    private const string Text = "Target player draws X cards.";
    private static readonly MagicMana.ManaCost Price = new(0, [MagicColors.Blue, MagicColors.Blue]);
    private static readonly PlayerTargetSpec Target = new();
    private static readonly DrawInstruction Effect = new();

    private static readonly IReadOnlyDictionary<string, (string Edition, string Slot)> Printings =
        new Dictionary<string, (string, string)>(StringComparer.Ordinal)
        {
            [AlphaPrinting] = ("Limited Edition Alpha", "51"), // Physical collector number 50.
            ["braingeyser|limited-edition-beta"] = ("Limited Edition Beta", "51"),
            ["braingeyser|unlimited-edition"] = ("Unlimited Edition", "51"),
            ["braingeyser|revised-edition"] = ("Revised Edition", "50"),
            ["braingeyser|masters-edition-iv"] = ("Masters Edition IV", "40"),
        };

    internal static bool IsCandidate(CardDefinition card) => card.Name == Name
        && Printings.Values.Any(row => row.Edition == card.SetCode);
    internal static bool IsKnownPrinting(string id) => Printings.ContainsKey(id);
    internal static string? PrintingForSpellId(string? id) =>
        id is not null && id.EndsWith(SpellSuffix, StringComparison.Ordinal) && IsKnownPrinting(id[..^SpellSuffix.Length])
            ? id[..^SpellSuffix.Length] : null;

    private static bool MatchesPrinting(string name, string id, string? edition, string? slot) =>
        name == Name && Printings.TryGetValue(id, out var row) && (edition, slot) == row;

    internal static OracleInterpreter.Result? ReadOracle(XmageCard card) =>
        MatchesPrinting(card.Name, card.Id, card.SetName, card.CollectorNumber)
        && card.Rarity == "R" && card.ManaCost == Cost && card.OracleText == Text && card.Types is [MagicCardTypes.Sorcery]
        && card.Power.Length == 0 && card.Toughness.Length == 0 && card.Loyalty is null ? new([], [], []) : null;

    internal static bool Matches(CardDefinition card) =>
        MatchesPrinting(card.Name, card.Id, card.SetCode, card.CollectorNumber)
        && card.Rarity == "R" && card.PrintedManaCost == Cost && card.ManaValue == 0 && card.ManaColors is ["Blue", "Blue"]
        && card.OracleText == Text && card.RulesText == Text && card.Types is [MagicCardTypes.Sorcery]
        && card.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 } && card.Abilities.Count == 0 && card.Keywords.Count == 0;

    internal static ICardAbility? ReadSpell(CardDefinition card) => Matches(card)
        ? new ActivatedAbility(card.Id + SpellSuffix, "Cast " + Name, [new MagicManaCost(Price)], [Target], [Effect], Text) : null;

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => Matches(card)
        && pool.GetTiming(card) == CardTiming.MainPhase && IsBasePrice(pool.GetManaCost(card))
        && pool.GetTargetSpecs(card) is [var target] && ReferenceEquals(target, Target)
        && pool.SpellEntryOf(card.Id) is { } spell && spell.Id == card.Id + SpellSuffix
        && IsProgram(spell) && pool.GetAbilities(card).Count == 0;

    internal static bool IsProgram(ICardAbility? ability) => ability is ActivatedAbility
        { Id: var id, Text: Text, Costs: [MagicManaCost cost], Targets: [var target], Effects: [var effect],
            IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0 }
        && PrintingForSpellId(id) is not null && IsBasePrice(cost.Cost)
        && ReferenceEquals(target, Target) && ReferenceEquals(effect, Effect);

    private static bool IsBasePrice(MagicMana.ManaCost cost) => cost is { Value: 0, Colors: [MagicColors.Blue, MagicColors.Blue] };

    internal static bool TryGetDrawCount(StackEntry entry, out int count)
    {
        count = 0;
        var resolution = entry.Resolution;
        return entry.Kind == StackItemKind.Spell && IsProgram(resolution.Ability)
            && resolution.Source == entry.SourceCard && resolution.Controller == entry.Controller
            && resolution.Targets.Count == 0 && resolution.StackTargets.Count == 0
            && resolution.PlayerTargets.Count == 1 && XValue.TryRead(resolution.ChosenModes, out count);
    }

    private sealed class DrawInstruction : EffectComponent
    {
        public override string Id => "draw-target-player:x";
        public override string Describe() => Text;

        public override void Resolve(EffectContext context)
        {
            if (context.PlayerTargetOrNull(0) is not { } target
                || !XValue.TryRead(context.Resolution.ChosenModes, out var count) || count == 0) return;
            context.Log($"{target.Id} is instructed to draw {count} card(s).");
            // One empty-library attempt is enough to mark the loss. Do not spin through a huge X.
            var library = context.State.Zone(ZoneId.Of(ZoneKind.Library, target.Id));
            context.Runtime.DrawCard(target.Id, (int)Math.Min(count, (long)library.Count + 1));
        }
    }
}
