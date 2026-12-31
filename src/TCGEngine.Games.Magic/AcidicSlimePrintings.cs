// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

namespace TCGEngine.Games.Magic;

/// <summary>Exact bundled bindings for the three Acidic Slime text variants.</summary>
internal static class AcidicSlimePrintings
{
    internal const string Name = "Acidic Slime";
    internal const string Subject = "artifact, enchantment, or land";
    // The catalogue parser removes the italic tags before either reader sees this field.
    internal const string Reminder = "Deathtouch (Any amount of damage this deals to a creature is enough to destroy it.)";
    private const string LegacyEntry = "When Acidic Slime enters the battlefield, destroy target " + Subject + ".";
    private const string ModernEntry = "When this creature enters, destroy target " + Subject + ".";
    private const string WithReminder = Reminder + "$" + LegacyEntry;
    private const string WithoutReminder = "Deathtouch$" + LegacyEntry;
    private const string Modern = "Deathtouch$" + ModernEntry;

    // FNM uses historical slot 145 for f12:6. Commander Legends 673 is the second row in its edition.
    private static readonly IReadOnlyDictionary<(string Edition, string Collector), string> Texts =
        new Dictionary<(string, string), string>
        {
            [("Commander 2013", "134")] = WithReminder,
            [("Duel Decks: Jace vs. Vraska", "64")] = WithReminder,
            [("Friday Night Magic", "145")] = WithReminder,
            [("Magic 2010", "165")] = WithReminder,
            [("Magic 2011", "161")] = WithReminder,
            [("Magic 2012", "161")] = WithReminder,
            [("Magic 2013", "159")] = WithReminder,
            [("Commander 2011", "140")] = WithReminder,
            [("Commander 2015", "173")] = WithReminder,
            [("Commander Anthology", "90")] = WithReminder,
            [("Commander 2018", "127")] = WithoutReminder,
            [("Commander 2020", "165")] = WithoutReminder,
            [("Zendikar Rising Commander", "59")] = WithoutReminder,
            [("Commander Legends", "421")] = WithoutReminder,
            [("Commander Legends", "673")] = WithoutReminder,
            [("Forgotten Realms Commander", "151")] = WithoutReminder,
            [("Commander Masters", "270")] = WithoutReminder,
            [("Modern Horizons 3 Commander", "218")] = WithoutReminder,
            [("Teenage Mutant Ninja Turtles Eternal", "48")] = Modern,
        };

    internal static bool Matches(string id, string? edition, string? collector, string? rarity, string text) =>
        rarity == "U" && edition is not null && collector is not null
        && Texts.TryGetValue((edition, collector), out var exact) && text == exact
        && id == "acidic-slime|" + XmageCard.Slug(edition) + ((edition, collector) == ("Commander Legends", "673") ? "#1" : "");
}
