// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>The two bundled Vile Entomber printings share one mandatory graveyard search.</summary>
internal static class VileEntomberRecipe
{
    internal const string Name = "Vile Entomber";
    internal const string Suffix = ":trigger0";
    private const string Horizons = "vile-entomber|modern-horizons-2";
    private const string Foundations = "vile-entomber|foundations";
    private const string Body = ", search your library for a card, put that card into your graveyard, then shuffle.";
    private const string LegacyEntry = "When Vile Entomber enters the battlefield" + Body;
    private const string ShortEntry = "When Vile Entomber enters" + Body;
    private const string CurrentEntry = "When this creature enters" + Body;
    private const string Keyword = "Deathtouch$";
    private const string Price = "{2}{B}{B}";

    private static bool Matches(string id, string name, string? set, string? collector, string? cost,
        IReadOnlyList<string> types, string text) => name == Name && cost == Price && types is [MagicCardTypes.Creature, "Zombie Warlock"]
        && ((id, set, collector) switch
        {
            (Horizons, "Modern Horizons 2", "108") => text == Keyword + LegacyEntry || text == Keyword + CurrentEntry,
            (Foundations, "Foundations", "616") => text == Keyword + ShortEntry || text == Keyword + CurrentEntry,
            _ => false,
        });

    internal static bool HasPrintedProgram(XmageCard card) => card.Power == "2" && card.Toughness == "2" && card.Loyalty is null
        && Matches(card.Id, card.Name, card.SetName, card.CollectorNumber, card.ManaCost, card.Types, card.OracleText);

    internal static OracleInterpreter.Result Read(XmageCard card) => HasPrintedProgram(card)
        ? new([new TriggeredAbility(card.Id + Suffix, "Triggered ability", TriggerType.OnEnterBattlefield,
            [], [], [new VileEntomberSearchEffect()], card.OracleText[Keyword.Length..])], [], [MagicKeywords.Deathtouch])
        : new([], [card.OracleText], []);

    internal static string? Source(ICardAbility? ability)
    {
        if (ability is not TriggeredAbility { Trigger: TriggerType.OnEnterBattlefield, NeedsOnBattlefield: true, Step: "",
                Costs.Count: 0, Targets.Count: 0, Conditions.Count: 0, Effects: [VileEntomberSearchEffect] }
            || !ability.Id.EndsWith(Suffix, StringComparison.Ordinal)) return null;
        var id = ability.Id[..^Suffix.Length];
        return (id, ability.Text) is (Horizons, LegacyEntry or CurrentEntry) or (Foundations, ShortEntry or CurrentEntry) ? id : null;
    }

    internal static bool Supports(CardDefinition card, ICardAbility ability) => Source(ability) == card.Id
        && card.RulesText == card.OracleText && card.OracleText == Keyword + ability.Text
        && card.Stats is { Power: 2, Toughness: 2, Extra.Count: 0 } && card.Keywords is [MagicKeywords.Deathtouch]
        && Matches(card.Id, card.Name, card.SetCode, card.CollectorNumber, card.PrintedManaCost, card.Types, card.OracleText);

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => pool.GetAbilities(card) is [TriggeredAbility entry]
        && Supports(card, entry) && pool.GetManaCost(card) is { Value: 2, Colors: [MagicColors.Black, MagicColors.Black] }
        && card.Costs is [MagicManaCost { Cost: { Value: 2, Colors: [MagicColors.Black, MagicColors.Black] } }]
        && pool.GetTargetSpecs(card).Count == 0 && pool.TargetsEntryOf(card.Id).Count == 0
        && MagicCardPool.StaticEffectsOf(card).Count == 0 && pool.SpellEntryOf(card.Id) is null;
}

internal sealed class VileEntomberSearchEffect() : GraveyardLibrarySearchEffect(StackItemKind.TriggeredAbility);
