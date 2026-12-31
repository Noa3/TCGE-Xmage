// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Core;

/// <summary>
/// Magic's commander (CR 903): the leader of <see cref="DeckBuilder"/> under the name Magic's code and tests use, and what
/// CR 903.3 asks of the commander's card.
/// </summary>
public sealed partial class DeckBuilder
{
    /// <summary>The commander, once one is set: <see cref="Leader"/>. CR 903.5a counts it among the hundred.</summary>
    public CardDefinition? Commander => Leader;

    /// <summary>Removes the commander designation without removing any card copies.</summary>
    public void ClearCommander() => ClearLeader();

    /// <summary>Sets the commander, and says why if it cannot be one.</summary>
    public string? SetCommander(string cardName) => SetLeader(cardName);

    partial void NameLeader(ref string word) => word = "commander";

    partial void CheckLeader(CardDefinition definition, ref string? refusal)
    {
        // CR 903.3a: eine legendäre Kreatur oder ein legendärer Planeswalker.
        //
        // Drei Pruefungen in dieser Reihenfolge, und die Reihenfolge ist nicht Kosmetik - sie
        // entscheidet, welcher der moeglichen Gruende genannt wird:
        //
        // 1. Land. Kein Land kann Kommandeur sein, und die Meldung "ist ein Land" ist die, die
        //    weiterhilft, wenn die Karte auch nicht legendaer waere.
        // 2. Legendaer. Fehlt dieser Typ, ist die Karte kein Kommandeur - egal was sonst.
        // 3. Kreatur oder Planeswalker. Ein legendäres Artefakt, eine Aura, ein Land oder ein
        //    Enchantment ist kein Kommandeur. Arcane Signet und Ring of Valkas sind legendär und
        //    trotzdem keine Kommandeure, weil die Regel eine Kreatur oder einen Planeswalker
        //    verlangt.
        //
        // Die dritte Pruefung stand vorher nicht da. Sie hat keine der 82 Decks gerettet und zwei
        // gaenommene Faelle korrigiert - Arcane Signet waer als Kommandeur durchgegangen, obwohl
        // Magic es verbietet.
        if (definition.HasType("Land"))
            { refusal = $"{definition.Name} is a land, so it cannot be a commander."; return; }

        if (!definition.HasType("Legendary"))
            { refusal = $"{definition.Name} is not legendary, so it cannot be a commander."; return; }

        // CR 903.3: eine Kreatur, ein Fahrzeug oder ein Raumschiff - jeweils mit gedruckten
        // P/T-Werten. Das sind drei Faelle und nicht zwei, und der dritte fehlte: ein legendäres
        // Raumschiff wie Inspirit, Flagship Vessel (5/5) wurde abgelehnt mit "weder eine Kreatur
        // noch ein Planeswalker", obwohl die Karte genau das ist, was die Regel erlaubt.
        //
        // Die P/T-Bedingung wird nicht geprueft. Ein Fahrzeug hat sie nach CR 301.7a immer gedruckt,
        // und ein Raumschiff ohne sie gibt es nicht; die Pruefung wuerde eine Karte ablehnen, deren
        // Zahlen der Katalog schlicht nicht geladen hat - und dann waere die Meldung falsch.
        if (!definition.HasType("Creature")
            && !definition.HasType("Planeswalker")
            && !definition.HasType("Vehicle")
            && !definition.HasType("Spacecraft"))
        {
            refusal = $"{definition.Name} is legendary but neither a creature, a planeswalker, a Vehicle nor a Spacecraft, so it cannot be a commander (CR 903.3).";
            return;
        }
    }
}
