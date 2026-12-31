// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using Godot;
using TCGEngine.Client.Presentation;

namespace TCGEngine.Client;

/// <summary>
/// The Magic part of <c>--play-check</c>: without a card list, the question and each state of its download
/// (<c>--play-check-list=&lt;local address&gt;</c> serves <c>/half</c>, <c>/wrong</c>, <c>/slow</c> and <c>/good</c>,
/// <c>--play-check-closed=&lt;address nobody answers&gt;</c>), then one quick match against the bot.
/// </summary>
public partial class App
{
    private async Task<bool> PlayCheckMagic()
    {
        if (!MagicCardListDialog.UseStored() && !await PlayCheckMagicCardList()) return false;
        ShowQuickMagicSetup();
        if (!await PlayCheckWaitFor(() => PlayCheckFind<BaseButton>("StartQuickMagic") is { } start && start.IsVisibleInTree(), 20)) return false;
        await PlayCheckShot("quick-setup");
        PlayCheckPress("StartQuickMagic");
        return await PlayCheckMatch();
    }

    private async Task<bool> PlayCheckMagicCardList()
    {
        if (!await PlayCheckWaitFor(() => PlayCheckFind<Control>("MagicCardListDialog") is not null, 20))
        {
            GD.Print("PLAY_CHECK: no card list question");
            return false;
        }
        await PlayCheckWait(800);
        await PlayCheckShot("list-question");
        var states = new List<(string State, string? Address, bool Cancel)>();
        if (PlayCheckArg("play-check-list") is { } list)
        {
            states.Add(("no-server", PlayCheckArg("play-check-closed") ?? "http://127.0.0.1:9/mtg-cards-data.txt", false));
            states.Add(("broken-off", list + "/half", false));
            states.Add(("wrong-content", list + "/wrong", false));
            states.Add(("cancelled", list + "/slow", true));
            states.Add(("installed", list + "/good", false));
        }
        else states.Add(("installed", null, false)); // the pinned address
        foreach (var (state, address, cancel) in states)
        {
            // Read by .NET where the download starts; a variable set outside .NET after its start would not reach it.
            System.Environment.SetEnvironmentVariable("TCGE_MAGIC_CARD_LIST_URL", address);
            if (!PlayCheckPress("MagicCardListDownload")) return false;
            if (cancel)
            {
                await PlayCheckWaitFor(() => PlayCheckFind<ProgressBar>("MagicCardListProgress") is { Value: > 0 }, 60);
                await PlayCheckShot("list-progress");
                PlayCheckPress("MagicCardListCancel");
            }
            await PlayCheckWaitFor(() => PlayCheckFind<Control>("MagicCardListCancel") is { Visible: false }, 600);
            await PlayCheckWait(300);
            await PlayCheckShot("list-" + state);
            GD.Print($"PLAY_CHECK: list {state}: {PlayCheckFind<Label>("MagicCardListStatus")?.Text}");
        }
        if (!MagicCardListDialog.UseStored()) return false;
        PlayCheckPress("MagicCardListLater");
        await PlayCheckWait(500);
        return true;
    }
}
