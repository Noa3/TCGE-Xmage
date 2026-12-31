// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

namespace TCGEngine.Games.Magic;

internal static class NekrataalPrintings
{
    internal const string Name = "Nekrataal";
    internal const string Subject = "nonartifact, nonblack creature";
    internal const string FirstStrikeReminder = "First strike (This creature deals combat damage before creatures without first strike.)";
    internal const string NoRegeneration = " That creature can't be regenerated.";
    private const string Instruction = ", destroy target " + Subject + "." + NoRegeneration;
    private const string LegacyEntry = "When Nekrataal enters the battlefield" + Instruction;
    private const string WithReminder = FirstStrikeReminder + "$" + LegacyEntry;
    private const string WithoutReminder = "First strike$" + LegacyEntry;
    private const string Modern = "First strike$When this creature enters" + Instruction;

    private static readonly IReadOnlyDictionary<(string Edition, string Collector), string> Texts =
        new Dictionary<(string, string), string>
        {
            [("Battle Royale Box Set", "46")] = WithReminder,
            [("Commander 2014", "152")] = WithoutReminder,
            [("Duel Decks: Jace vs. Vraska", "62")] = WithReminder,
            [("Eighth Edition", "149")] = WithReminder,
            [("Ninth Edition", "149")] = WithReminder,
            [("Tenth Edition", "163")] = WithReminder,
            [("Visions", "66")] = Modern,
            [("Eternal Masters", "99")] = WithReminder,
        };

    internal static bool Matches(string id, string? edition, string? collector, string? rarity, string text) =>
        rarity == "U" && edition is not null && collector is not null
        && Texts.TryGetValue((edition, collector), out var exact) && text == exact
        && id == "nekrataal|" + XmageCard.Slug(edition);
}
