// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Client.Presentation;
using TCGEngine.Core;

namespace TCGEngine.Client;

/// <summary>The card pictures entry of the edition's menu: the pictures of every deck the game brings, in the shared download dialog.</summary>
public partial class App
{
    private void ShowMagicCardPictures()
    {
        if (_closing || !IsInsideTree()) return;
        var wanted = BundledMagicExampleDecks.For(false).Concat(BundledMagicExampleDecks.For(true))
            .SelectMany(example => ExampleCardNames(BundledMagicExampleDecks.Read(example.Id)))
            .Distinct(StringComparer.Ordinal).Select(name => new CardImageKey(name, "", "")).ToArray();
        if (wanted.Length > 0) OpenSelectedPictures("magic", null, wanted);
    }

    /// <summary>The card names of a packaged deck list ("4 Name" lines and its COMMANDER line); comments and headers are skipped.</summary>
    internal static IEnumerable<string> ExampleCardNames(string list)
    {
        foreach (var raw in list.Split('\n'))
        {
            var line = raw.Trim();
            if (line.StartsWith("COMMANDER:", StringComparison.Ordinal))
            {
                var commander = line["COMMANDER:".Length..].Trim();
                if (commander.Length > 0 && commander != "NONE") yield return commander;
                continue;
            }
            var space = line.IndexOf(' ');
            if (space <= 0 || !int.TryParse(line[..space], out _)) continue;
            var name = line[(space + 1)..].Trim();
            var set = name.IndexOf(" (", StringComparison.Ordinal);
            yield return set > 0 ? name[..set] : name;
        }
    }
}
