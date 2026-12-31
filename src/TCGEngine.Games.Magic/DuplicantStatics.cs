// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "As long as a card exiled with Duplicant is a creature card, Duplicant has the
/// power, toughness, and creature types of the last creature card exiled with
/// Duplicant. It's still a Shapeshifter." (Duplicant): a characteristic-defining
/// imprint static. The last card exiled by the source's own exile effects is
/// recorded as a single tag on the source (LinkedExile.Record); the base-stat
/// and subtype queries read it here. Both printed wordings are recognised.
/// </summary>
internal static partial class DuplicantStatics
{
    internal const string ImprintTagPrefix = "magic.imprint:";

    [GeneratedRegex(@"\AAs long as (?:the exiled card|a card exiled with .+?) is a creature card, [^,.]+? has that card's power, toughness, and creature types\.(?: It's still a Shapeshifter\.)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex CdaLine();

    internal static bool IsLine(string line) => CdaLine().IsMatch(line.Trim());

    internal static bool IsSource(CardDefinition definition) =>
        definition.OracleText.Split('$').Any(field => IsLine(field));

    /// <summary>The definition of the last creature card exiled with this permanent, if any.</summary>
    internal static CardDefinition? LastImprintedCreature(MatchState state, CardInstance card)
    {
        if (!IsSource(state.Cards.GetDefinition(card.Id))) return null;
        foreach (var tag in card.Tags)
        {
            if (!tag.StartsWith(ImprintTagPrefix, StringComparison.Ordinal)) continue;
            if (!long.TryParse(tag[ImprintTagPrefix.Length..], NumberStyles.None, CultureInfo.InvariantCulture, out var value)) return null;
            var exiled = state.Cards.TryGet(new CardInstanceId(value));
            return exiled is { Zone.Kind: ZoneKind.Exile } && state.Cards.GetDefinition(exiled.Id).HasType(MagicCardTypes.Creature)
                ? state.Cards.GetDefinition(exiled.Id) : null;
        }
        return null;
    }
}
