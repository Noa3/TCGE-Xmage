// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Other permanents you control have indestructible." and the older self-including wording
/// "&lt;Name&gt; and other permanents you control are indestructible." (Avacyn, Angel of Hope):
/// a standing grant read live from face-up Avacyn definitions on the battlefield (the Darksteel
/// Forge and Gloom patterns), consulted by MagicRules.HasBlockingKeyword and the keyword view.
/// The modern wording grants only other permanents (Avacyn's own indestructible is its printed
/// keyword line); the older wording grants the source too. The cast entry registers like
/// WinterOrbStatics' (a keyword creature with no activated or triggered abilities).
/// </summary>
internal static partial class AvacynStatics
{
    internal const string Line = "Other permanents you control have indestructible.";

    [GeneratedRegex(@"\A(?<name>.+) and other permanents you control are indestructible\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex IncludingSelfLine();

    internal enum Form { OthersOnly, IncludingSelf }

    internal static bool IsLine(string line) =>
        line.Trim() == Line || IncludingSelfLine().IsMatch(line.Trim());

    /// <summary>The grant form a definition prints, or null when it prints neither wording.</summary>
    internal static Form? FormOf(CardDefinition definition)
    {
        foreach (var field in definition.OracleText.Split('$'))
        {
            var line = field.Trim();
            if (line == Line) return Form.OthersOnly;
            if (IncludingSelfLine().Match(line) is { Success: true } match && match.Groups["name"].Value == definition.Name)
                return Form.IncludingSelf;
        }
        return null;
    }

    internal static bool IsSource(CardDefinition definition) => FormOf(definition) is not null;

    private static bool Matches(CardDefinition card) =>
        card.OracleText.Split('$').Where(field => field.Trim().Length > 0).ToArray() is var fields && fields.Length == 2
        && FormOf(card) is not null
        && fields[0].Trim().Split(',').All(word => word.Trim().Length > 0 && word.Trim().All(char.IsLetter))
        && card.Stats.Extra.Count == 0;

    internal static ICardAbility? ReadSpell(CardDefinition card, MagicMana.ManaCost? cost) =>
        Matches(card)
            ? new ActivatedAbility(card.Id + ":spell", "Cast " + card.Name,
                [new MagicManaCost(cost ?? new MagicMana.ManaCost(card.ManaValue, Array.Empty<MagicColors>()))], [], [], card.OracleText)
            : null;

    internal static bool Accept(MagicCardPool pool, CardDefinition definition) => Matches(definition)
        && pool.SpellEntryOf(definition.Id) is ActivatedAbility
            { IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0, Targets.Count: 0, Effects.Count: 0 } spell
        && spell.Text == definition.OracleText
        && pool.GetAbilities(definition).Count == 0;

    internal static bool IsGrantingSource(MatchState state, CardInstance source, PlayerId controller, CardInstanceId recipientId)
    {
        if (source.Zone.Kind != ZoneKind.Battlefield || source.Controller != controller
            || !MagicRules.HasPrintedAbilities(source)
            || !state.TryGetPlayer(source.Controller, out var owner) || owner.HasLost)
            return false;
        return FormOf(state.Cards.GetDefinition(source.Id)) switch
        {
            Form.OthersOnly => source.Id != recipientId,
            Form.IncludingSelf => true,
            _ => false,
        };
    }

    /// <summary>Whether this permanent is indestructible by an Avacyn its controller controls.</summary>
    internal static bool Grants(MatchState state, CardInstance recipient)
    {
        if (recipient.Zone.Kind != ZoneKind.Battlefield || recipient.IsFaceDown) return false;
        foreach (var source in state.Battlefields)
            if (IsGrantingSource(state, source, recipient.Controller, recipient.Id)) return true;
        return false;
    }
}
