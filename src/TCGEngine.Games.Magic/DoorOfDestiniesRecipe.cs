// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Door of Destinies' cast registration: "As Door of Destinies enters the battlefield,
/// choose a creature type. Whenever you cast a spell of the chosen type, put a charge
/// counter on Door of Destinies. Creatures you control of the chosen type get +1/+1 for
/// each charge counter on Door of Destinies." The entry choice, the cast trigger and the
/// counted chosen-type static are read by their own readers; the legacy spell walk
/// refuses the printings whole over the entry-choice sentence, so the spell is
/// registered here as the empty cast the permanent itself carries.
/// </summary>
internal static class DoorOfDestiniesRecipe
{
    internal static bool Knows(string name) => name == "Door of Destinies";

    private static bool Matches(CardDefinition card)
    {
        if (!Knows(card.Name) || !card.HasType(MagicCardTypes.Artifact)) return false;
        var lines = card.OracleText.Split('$').Select(line => line.Trim()).ToArray();
        return lines.Length == 3
            && AsEntersCreatureTypeChoice.Read(card.Name, card.Types, lines[0])
            && (lines[1] == $"Whenever you cast a spell of the chosen type, put a charge counter on {card.Name}."
                || lines[1] == "Whenever you cast a spell of the chosen type, put a charge counter on this artifact.")
            && StaticCreatureGrants.Read(lines[2], card.Name) is { ChosenTypeSubject: true, Times: not null };
    }

    internal static ICardAbility? ReadSpell(CardDefinition card, MagicMana.ManaCost? cost) =>
        Matches(card)
            ? new ActivatedAbility(card.Id + ":spell", "Cast " + card.Name,
                [new MagicManaCost(cost ?? new MagicMana.ManaCost(card.ManaValue, Array.Empty<MagicColors>()))], [], [], card.OracleText)
            : null;
}
