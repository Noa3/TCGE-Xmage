// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class RoyalEntryRecipe
{
    private const string Thorn = "Thorn of the Black Rose", Sneak = "Aarakocra Sneak";
    internal static bool Knows(string name) => name is Thorn or Sneak;
    private static RoyalDesignation Designation(string name) => name == Thorn ? RoyalDesignation.Monarch : RoyalDesignation.Initiative;
    private static string Keyword(string name) => name == Thorn ? MagicKeywords.Deathtouch : MagicKeywords.Flying;
    private static string Entry(string name) => $"When {name} enters the battlefield, you " + (name == Thorn ? "become the monarch." : "take the initiative.");
    private static bool Matches(string name, string cost, IReadOnlyList<string> types, string text) => Knows(name)
        && cost == (name == Thorn ? "{3}{B}" : "{3}{U}") && types is ["Creature", var subtype]
        && subtype == (name == Thorn ? "Human Assassin" : "Bird Rogue")
        && (text == (name == Thorn ? "Deathtouch$" : "Flying$") + Entry(name) || name == Thorn && text == "Deathtouch (Any amount of damage this deals to a creature is enough to destroy it.)$" + Entry(name));
    private static bool Matches(CardDefinition c) => Matches(c.Name, c.PrintedManaCost ?? "", c.Types, c.OracleText)
        && c.RulesText == c.OracleText && c.Stats is { Power: 1, Extra.Count: 0 } && c.Stats.Toughness == (c.Name == Thorn ? 3 : 4)
        && c.Keywords.SequenceEqual([Keyword(c.Name)]);
    internal static OracleInterpreter.Result? Read(XmageCard c) => Matches(c.Name, c.ManaCost, c.Types, c.OracleText)
        && c.Power == "1" && c.Toughness == (c.Name == Thorn ? "3" : "4")
        ? new([new TriggeredAbility(c.Id + ":event0", Entry(c.Name), TriggerType.OnEnterBattlefield, [], [], [new TakeDesignationEffect(Designation(c.Name))], Entry(c.Name))], [], [Keyword(c.Name)]) : null;
    internal static ICardAbility? Spell(CardDefinition c, MagicMana.ManaCost? price) => Matches(c)
        ? new ActivatedAbility(c.Id + ":spell", "Cast " + c.Name, [new MagicManaCost(price ?? new(3, [c.Name == Thorn ? MagicColors.Black : MagicColors.Blue]))], [], [], c.OracleText) : null;
    internal static bool Supports(CardDefinition c, TriggeredAbility a) => Matches(c) && a.Id == c.Id + ":event0" && a.Text == Entry(c.Name)
        && a is { Trigger: TriggerType.OnEnterBattlefield, Costs.Count: 0, Targets.Count: 0, Conditions.Count: 0, NeedsOnBattlefield: true, Step.Length: 0 }
        && a.Effects is [TakeDesignationEffect effect] && effect.Designation == Designation(c.Name);
}

internal static partial class ImportedTextCoverage
{
    private static bool AcceptRoyalEntry(MagicCardPool pool, CardDefinition c) => pool.GetAbilities(c) is [TriggeredAbility entry] && RoyalEntryRecipe.Supports(c, entry)
        && pool.GetTargetSpecs(c).Count == 0 && MagicCardPool.StaticEffectsOf(c).Count == 0
        && pool.SpellEntryOf(c.Id) is ActivatedAbility { Activation.Count: 0, Effects.Count: 0, Targets.Count: 0, IsManaAbility: false } spell
        && spell.Id == c.Id + ":spell" && spell.Text == c.OracleText && PriceMatches(pool, c, spell, 3, [c.Name == "Aarakocra Sneak" ? MagicColors.Blue : MagicColors.Black]);
}
