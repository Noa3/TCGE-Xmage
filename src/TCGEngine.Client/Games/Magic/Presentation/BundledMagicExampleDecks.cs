// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Games.Magic;
using TCGEngine.Server;

namespace TCGEngine.Client.Presentation;

/// <summary>The verified casual deck examples, packaged with the client rather than read from a checkout.</summary>
public static class BundledMagicExampleDecks
{
    /// <summary>One packaged deck as a choice: its id, its name's catalogue key, and the colour its picture shows.</summary>
    public readonly record struct Example(int Id, string Label, string Picture);

    private static readonly Example[] Constructed =
    [
        new(0, "deck_examples.white", "white"), new(1, "deck_examples.black", "black"), new(2, "deck_examples.blue", "blue"),
        new(3, "deck_examples.green", "green"), new(4, "deck_examples.red", "red"), new(5, "deck_examples.mana_constructs", "artifact"),
    ];

    private static readonly Example[] Commander =
    [
        new(7, "deck_examples.dragon_commander", "red"), new(8, "deck_examples.elf_commander", "green"),
        new(9, "deck_examples.angel_commander", "white"), new(10, "deck_examples.thopter_commander", "blue"),
        new(11, "deck_examples.harvest_commander", "black"), new(6, "deck_examples.white_commander", "white"),
    ];

    public static IReadOnlyList<Example> For(bool commander) => commander ? Commander : Constructed;

    public static bool IsForFormat(int id, string? formatName) =>
        formatName == MagicFormat.Constructed.Name && Constructed.Any(example => example.Id == id)
        || formatName == MagicFormat.Commander.Name && Commander.Any(example => example.Id == id);

    public static string Read(int id)
    {
        var filename = id switch
        {
            0 => "WhiteLifegainPreview.txt",
            1 => "BlackDrawPreview.txt",
            2 => "BlueCounterPreview.txt",
            3 => "GreenNaturePreview.txt",
            4 => "RedHastePreview.txt",
            5 => "ManaConstructsPreview.txt",
            6 => "WhiteCommanderPreview.txt",
            7 => "RedGreenDragonCommander.txt",
            8 => "GreenElfCommander.txt",
            9 => "WhiteAngelCommander.txt",
            10 => "BlueThopterCommander.txt",
            11 => "BlackHarvestCommander.txt",
            _ => throw new ArgumentOutOfRangeException(nameof(id)),
        };
        using var stream = typeof(BundledMagicExampleDecks).Assembly
            .GetManifestResourceStream("TCGEngine.Client.DeckExamples." + filename)
            ?? throw new InvalidDataException("Packaged deck example is missing.");
        using var reader = new StreamReader(stream); var text = reader.ReadToEnd();
        if (string.IsNullOrWhiteSpace(text) || text.Length > UserDeckStore.MaxDeckChars)
            throw new InvalidDataException("Packaged deck example is empty or too large.");
        return text;
    }
}
