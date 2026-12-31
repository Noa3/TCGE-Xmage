// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "If [an artifact or creature / a land / a Wizard under your control / a permanent] entering the battlefield
/// causes a triggered ability of a permanent you control to trigger, that ability triggers an additional time."
/// (Yarok, Panharmonicon, Virtue of Knowledge, Starfield Vocalist, Ancient Greenwarden, Naban, Traveling Chocobo):
/// each face-up doubler its controller controls adds one more copy of every entry-caused trigger whose entering
/// permanent matches the doubler's printed qualifier (MagicRules.CollectEntryTriggers / CollectEntryWatchers).
/// </summary>
internal static partial class EntryTriggerDoubling
{
    internal const string Line = "If a permanent entering the battlefield causes a triggered ability of a permanent you control to trigger, that ability triggers an additional time.";

    [GeneratedRegex(@"\AIf (?<what>.+?) entering(?: the battlefield)?(?<under> under your control)? causes a triggered ability of a permanent you control to trigger, that ability triggers an additional time\.\z",
        RegexOptions.CultureInvariant)]
    private static partial Regex DoublingLine();

    internal static bool IsLine(string line) => DoublingLine().Match(line.Trim()).Success;

    internal static bool IsSource(CardDefinition definition) =>
        definition.OracleText.Split('$').Any(field => IsLine(field));

    /// <summary>How many doubling permanents the trigger's controller controls whose qualifier matches the entering card.</summary>
    internal static int CountFor(MatchState state, PlayerId controller, CardInstanceId enteringId) =>
        state.Battlefields.Count(source => source.Controller == controller && !source.IsFaceDown
            && MagicRules.HasPrintedAbilities(source) && IsSource(state.Cards.GetDefinition(source.Id))
            && QualifierMatches(state, source, enteringId));

    private static bool QualifierMatches(MatchState state, CardInstance source, CardInstanceId enteringId)
    {
        var text = state.Cards.GetDefinition(source.Id).OracleText;
        foreach (var field in text.Split('$'))
        {
            if (DoublingLine().Match(field.Trim()) is not { Success: true } match) continue;
            if (Matches(state, source, enteringId, match)) return true;
        }
        return false;
    }

    private static bool Matches(MatchState state, CardInstance source, CardInstanceId enteringId, Match match)
    {
        var what = match.Groups["what"].Value.Trim();
        var scope = match.Groups["under"].Success;
        if (what.EndsWith(" you control", StringComparison.Ordinal))
        {
            scope = true;
            what = what[..^" you control".Length].TrimEnd();
        }
        if (scope && state.Cards.Get(enteringId).Controller != source.Controller) return false;
        var atoms = what.Split([" or ", " and "], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (atoms.Length == 0) return false;
        foreach (var raw in atoms)
        {
            var atom = raw.StartsWith("an ", StringComparison.Ordinal) ? raw[3..]
                : raw.StartsWith("a ", StringComparison.Ordinal) ? raw[2..] : raw;
            if (atom.Length > 0 && AtomMatches(state, enteringId, atom)) return true;
        }
        return false;
    }

    private static bool AtomMatches(MatchState state, CardInstanceId enteringId, string atom)
    {
        if (atom is "permanent" or "nontoken permanent" or "token")
            return atom == "permanent"
                || (atom == "token") == state.Cards.Get(enteringId).IsToken;
        if (atom is "legendary permanent")
            return MagicRules.CurrentSupertypeSymbols(state, enteringId).Any(s => s.Equals("Legendary", StringComparison.OrdinalIgnoreCase));
        if (atom.Equals("artifact", StringComparison.OrdinalIgnoreCase)) return MagicRules.HasCurrentType(state, enteringId, MagicCardTypes.Artifact);
        if (atom.Equals("creature", StringComparison.OrdinalIgnoreCase)) return MagicRules.HasCurrentType(state, enteringId, MagicCardTypes.Creature);
        if (atom.Equals("land", StringComparison.OrdinalIgnoreCase)) return MagicRules.HasCurrentType(state, enteringId, MagicCardTypes.Land);
        if (atom.Equals("enchantment", StringComparison.OrdinalIgnoreCase)) return MagicRules.HasCurrentType(state, enteringId, MagicCardTypes.Enchantment);
        if (atom.Equals("planeswalker", StringComparison.OrdinalIgnoreCase)) return MagicRules.HasCurrentType(state, enteringId, MagicCardTypes.Planeswalker);
        // A creature type ("Wizard", "Bird").
        return CreatureTypes.All.Contains(atom, StringComparer.Ordinal)
            && MagicRules.HasCurrentSubtype(state, enteringId, atom);
    }

    // A doubler whose whole text is the doubling sentence (Virtue of Knowledge) casts like
    // Blood Moon: an empty spell program, admitted by its own Accept arm.
    internal static bool IsWholeText(CardDefinition card) => Matches(card);

    private static bool Matches(CardDefinition card) =>
        card.OracleText.Split('$').Where(field => field.Trim().Length > 0).ToArray() is var fields && fields.Length == 1
        && IsLine(fields[0])
        && card.Keywords.Count == 0 && card.Stats.Extra.Count == 0;

    internal static ICardAbility? ReadSpell(CardDefinition card, MagicMana.ManaCost? cost) =>
        Matches(card)
            ? new ActivatedAbility(card.Id + ":spell", "Cast " + card.Name,
                [new MagicManaCost(cost ?? new MagicMana.ManaCost(card.ManaValue, Array.Empty<MagicColors>()))], [], [], card.OracleText)
            : null;

    internal static bool Accept(MagicCardPool pool, CardDefinition definition) => Matches(definition)
        && pool.GetAbilities(definition).Count == 0 && pool.GetTargetSpecs(definition).Count == 0
        && pool.SpellEntryOf(definition.Id) is ActivatedAbility
            { IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0, Targets.Count: 0, Effects.Count: 0 } spell
        && spell.Text == definition.OracleText;
}
