// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using Godot;

namespace TCGEngine.Client.Presentation;

public sealed partial record QuickStartMemory
{
    /// <summary>The Commander table was picked last, not the duel.</summary>
    public bool MagicCommander { get; init; }

    /// <summary>Bots at the Commander table; a duel has one.</summary>
    public int MagicOpponents { get; init; } = 3;

    /// <summary>The decks picked last, by <see cref="QuickMagicDeck.Id"/>: a deck of the player's folder has no fixed place in a list.</summary>
    public string MagicPlayerDeck { get; init; } = "example:3";
    public string MagicBotDeck { get; init; } = "example:4";
    public bool MagicOpeningHandAssist { get; init; }
    static partial void LoadGames(ConfigFile config, QuickStartMemory defaults, ref QuickStartMemory memory) => memory = memory with
    {
        MagicCommander = Bool(config, "magic_commander", defaults.MagicCommander),
        MagicOpponents = Int(config, "magic_opponents", defaults.MagicOpponents),
        MagicPlayerDeck = Text(config, "magic_player_deck_id", defaults.MagicPlayerDeck),
        MagicBotDeck = Text(config, "magic_bot_deck_id", defaults.MagicBotDeck),
        MagicOpeningHandAssist = Bool(config, "magic_opening_hand_assist", defaults.MagicOpeningHandAssist),
    };

    partial void SaveGames(ConfigFile config)
    {
        config.SetValue(Section, "magic_commander", MagicCommander);
        config.SetValue(Section, "magic_opponents", MagicOpponents);
        config.SetValue(Section, "magic_player_deck_id", MagicPlayerDeck);
        config.SetValue(Section, "magic_bot_deck_id", MagicBotDeck);
        config.SetValue(Section, "magic_opening_hand_assist", MagicOpeningHandAssist);
    }
}
