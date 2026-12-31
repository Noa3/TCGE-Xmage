// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.XMage;

namespace TCGEngine.XMage.Bridge;

/// <summary>
/// The command line of the XMage bridge.
/// </summary>
/// <remarks>
/// Three jobs, like the own server's <c>Main</c>: parse, say what it is going to do, run. The banner
/// names the XMage endpoint and the stage boundary on purpose - an operator who starts a bridge and finds
/// a lobby that cannot start a match should learn that from the console before a player learns it from a
/// refusal.
/// </remarks>
public static class Program
{
    public static async Task<int> Main(string[] args)
    {
        if (args.Any(argument => argument is "--help" or "-h"))
        {
            Console.WriteLine(BridgeConfig.HelpText);
            return 0;
        }

        if (!BridgeConfig.TryParse(args, out var config, out var error))
        {
            await Console.Error.WriteLineAsync(error ?? "Could not read the options.").ConfigureAwait(false);
            return 2;
        }

        using var exit = new CancellationTokenSource();
        Console.CancelKeyPress += (_, eventArgs) =>
        {
            eventArgs.Cancel = true;
            exit.Cancel();
        };

        Console.WriteLine($"TCGEngine XMage bridge -> XMage {XmageWireVersion.Oldest} to {XmageWireVersion.Newest} "
            + $"at {config!.XmageEndpoint}");
        Console.WriteLine($"  clients: ws://{config.Host}:{config.Port}/ws");
        Console.WriteLine($"  sign-in: "
            + (config.Guest is { Length: > 0 } fixedGuest
                ? $"every client as the guest '{fixedGuest}'"
                : "each client under its own name, folded into what XMage allows"));
        Console.WriteLine("  implemented: guest sign-in, table list, creating and joining a table with a "
            + "deck, every exact XMage deck type, uploading and choosing decks, lobby/table/game chat with "
            + "whispers, deck details for picture downloads, watching, Commander free-for-all with "
            + "more than two players, bots in free seats, the game view, prompts, actions, automatic "
            + "payment, rollback permission, conceding and leaving, best-of-three matches with the sideboard step "
            + "between games, booster drafts and sealed events of one set through the Limited screen, and coming back "
            + $"to a running match: a lost line to XMage is restored for up to {(int)config.ReturnWindow.TotalSeconds} seconds, "
            + "and a return ticket takes the seat back after the program was started again.");
        Console.WriteLine("  not yet: cube, random-set and Jumpstart events and constructed tournaments; host bots do not "
            + "come back after a restart; each refusal names itself instead of inventing a state.");

        await using var host = await BridgeHost.StartAsync(config).ConfigureAwait(false);
        Console.WriteLine($"  listening on port {host.Port}");

        try
        {
            await Task.Delay(Timeout.Infinite, exit.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Ctrl+C. The host below is disposed, which stops Kestrel and drops the clients, and each
            // client's XMage session leaves with its socket.
        }

        Console.WriteLine("bye");
        return 0;
    }
}
