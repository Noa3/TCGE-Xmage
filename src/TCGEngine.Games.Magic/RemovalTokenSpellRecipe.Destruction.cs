// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static partial class RemovalTokenSpellRecipe
{
    private enum TokenWording { Creates, Puts, CreatureCreates, CreaturePuts }
    private sealed record DestructionPrinting(string Set, string Number, TokenWording Wording = TokenWording.Creates, string IdSuffix = "", string? Rarity = null);

    private static readonly Dictionary<string, Program> DestructionPrograms = new(StringComparer.Ordinal)
    {
        ["Afterlife"] = Destroy("{2}{W}", 2, MagicColors.White, Creature, "a 1/1 white Spirit creature token with flying", true,
            new("Commander 2014", "64", TokenWording.Puts), new("Commander 2011", "2", TokenWording.Puts),
            new("Mercadian Masques", "1", TokenWording.Puts), new("Mirage", "205", TokenWording.Puts),
            new("Vintage Masters", "10", TokenWording.Puts)),
        ["Bake into a Pie"] = Build("{2}{B}{B}", 2, [MagicColors.Black, MagicColors.Black], [MagicCardTypes.Instant], Creature, "a Food token",
            [new("Throne of Eldraine", "76", "Destroy target creature. Create a Food token."),
             new("Jumpstart", "201", "Destroy target creature. Create a Food token."),
             new("Foundations", "169", "Destroy target creature. Create a Food token.")],
            new DestroyEffect(), FoodTokenRecipe.Token, tokenForCaster: true),
        ["Beast Within"] = Destroy("{2}{G}", 2, MagicColors.Green, AnyPermanent, "a 3/3 green Beast creature token", false,
            new("Commander 2016", "141", Rarity: "U"),
            new("Conspiracy: Take the Crown", "174", TokenWording.Puts), new("Duel Decks: Heroes vs. Monsters", "69", TokenWording.Puts),
            new("New Phyrexia", "103", TokenWording.Puts), new("Planechase 2012", "57", TokenWording.Puts),
            new("Planechase Anthology", "57"), new("Battlebond", "190"), new("Commander 2019", "157"), new("Commander 2020", "168"),
            new("Commander Legends", "423"), new("Commander 2021", "186"), new("Forgotten Realms Commander", "152"),
            new("Midnight Hunt Commander", "133"), new("Commander Legends: Battle for Baldur's Gate", "820"),
            new("New Capenna Commander", "282"), new("Dominaria United Commander", "129"),
            new("Phyrexia: All Will Be One Commander", "104"), new("Tales of Middle-earth Commander", "234"), new("Doctor Who", "228"),
            new("The Lost Caverns of Ixalan Commander", "233"), new("Modern Horizons 3 Commander", "223"),
            new("Bloomburrow Commander", "206"), new("Duskmourn: House of Horror Commander", "80"),
            new("Tarkir: Dragonstorm Commander", "249"), new("Edge of Eternities Commander", "93"), new("Marvel Super Heroes Commander", "169"),
            new("Marvel Universe", "33"), new("Marvel Universe", "75", IdSuffix: "#1"), new("Secrets of Strixhaven Commander", "263")),
        ["Bovine Intervention"] = Destroy("{1}{W}", 1, MagicColors.White, ArtifactOrCreature, "a 2/2 white Ox creature token", false,
            new("Outlaws of Thunder Junction", "6"), new("Marvel Super Heroes Commander", "123")),
        ["Emergency Eject"] = Destroy("{2}{W}", 2, MagicColors.White, Nonland, "a Lander token", false,
            new DestructionPrinting("Edge of Eternities", "14")),
        ["Get Lost"] = Build("{1}{W}", 1, [MagicColors.White], [MagicCardTypes.Instant], CreatureEnchantmentOrWalker, "two Map tokens",
            [new("The Lost Caverns of Ixalan", "14", "Destroy target creature, enchantment, or planeswalker. Its controller creates two Map tokens.")],
            new DestroyEffect(), MapTokenRecipe.Token, tokenCount: 2),
        ["Generous Gift"] = Destroy("{2}{W}", 2, MagicColors.White, AnyPermanent, "a 3/3 green Elephant creature token", false,
            new("Modern Horizons", "11"), new("Commander Legends", "375"), new("Commander Legends", "620", IdSuffix: "#1"),
            new("New Capenna Commander", "201"), new("Dominaria United Commander", "100"),
            new("Phyrexia: All Will Be One Commander", "70"), new("March of the Machine Commander", "187"), new("Commander Masters", "26"),
            new("Wilds of Eldraine Commander", "68"), new("The Lost Caverns of Ixalan Commander", "128"), new("Bloomburrow Commander", "106"),
            new("Marvel Super Heroes Commander", "133"), new("The Zeta Set", "4", Rarity: "C"),
            new("The Zeta Set", "125", IdSuffix: "#1", Rarity: "C"), new("The Zeta Set", "246", IdSuffix: "#2", Rarity: "C")),
        ["Harsh Annotation"] = Destroy("{1}{W}", 1, MagicColors.White, Creature, "a 1/1 white and black Inkling creature token with flying", false,
            new DestructionPrinting("Secrets of Strixhaven", "18")),
        ["Pongify"] = Destroy("{U}", 0, MagicColors.Blue, Creature, "a 3/3 green Ape creature token", true,
            new("Commander 2014", "120", TokenWording.Puts), new("Planar Chaos", "44", TokenWording.CreaturePuts),
            new("Double Masters", "62"), new("Modern Horizons 3 Commander", "190"), new("Tarkir: Dragonstorm Commander", "160")),
        ["Rapid Hybridization"] = Destroy("{U}", 0, MagicColors.Blue, Creature, "a 3/3 green Frog Lizard creature token", true,
            new("Gatecrash", "44", TokenWording.CreaturePuts), new("Commander 2015", "102", TokenWording.CreaturePuts),
            new("Commander 2021", "126", TokenWording.CreatureCreates), new("The Lost Caverns of Ixalan Commander", "166", TokenWording.CreatureCreates),
            new("Bloomburrow Commander", "111", TokenWording.CreatureCreates), new("Tarkir: Dragonstorm Commander", "162", TokenWording.CreatureCreates),
            new("Secrets of Strixhaven Commander", "198", TokenWording.CreatureCreates)),
        ["Stroke of Midnight"] = Destroy("{2}{W}", 2, MagicColors.White, Nonland, "a 1/1 white Human creature token", false,
            new("Wilds of Eldraine", "33"), new("Foundations", "148"), new("Tarkir: Dragonstorm Commander", "132"),
            new("Reality Fracture Commander", "35")),
    };

    private static Program Destroy(string mana, int generic, MagicColors color, string target, string tokenText, bool noRegeneration,
        params DestructionPrinting[] printings)
    {
        var prefix = $"Destroy target {target}. " + (noRegeneration ? "It can't be regenerated. " : string.Empty);
        return Build(mana, generic, [color], [MagicCardTypes.Instant], target, tokenText,
            printings.Select(p => new Printing(p.Set, p.Number, prefix + TokenInstruction(p.Wording, tokenText), p.IdSuffix, p.Rarity)).ToArray(),
            new DestroyEffect(noRegeneration));
    }

    private static string TokenInstruction(TokenWording wording, string tokenText) => wording switch
    {
        TokenWording.Creates => $"Its controller creates {tokenText}.",
        TokenWording.CreatureCreates => $"That creature's controller creates {tokenText}.",
        TokenWording.Puts => $"Its controller puts {tokenText} onto the battlefield.",
        TokenWording.CreaturePuts => $"That creature's controller puts {tokenText} onto the battlefield.",
        _ => throw new ArgumentOutOfRangeException(nameof(wording)),
    };
}
