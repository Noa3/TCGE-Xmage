// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class SpellInterpreter
{
    private enum GraveyardReturnKind { Any, Artifact, ArtifactOrEnchantment, InstantOrSorcery, Permanent, Sorcery, Green, Multicolored }
    private sealed record GraveyardReturnProgram(string Cost, string SpellType, string Subject, GraveyardReturnKind Kind,
        (string Set, string Number, string Rarity)[]? Printings = null);
    // Exact normal-layout programs verified against the whole-card reference. A simple MDFC face
    // is not a whole spell; leave unverified names/layouts and additional instructions unread.
    private static readonly IReadOnlyDictionary<string, GraveyardReturnProgram> GraveyardReturnPrograms =
        new Dictionary<string, GraveyardReturnProgram>(StringComparer.Ordinal)
        {
            ["Regrowth"] = new("{1}{G}", MagicCardTypes.Sorcery, "card", GraveyardReturnKind.Any),
            ["Recollect"] = new("{2}{G}", MagicCardTypes.Sorcery, "card", GraveyardReturnKind.Any),
            ["Elven Cache"] = new("{2}{G}{G}", MagicCardTypes.Sorcery, "card", GraveyardReturnKind.Any),
            ["Auroral Procession"] = new("{G}{U}", MagicCardTypes.Instant, "card", GraveyardReturnKind.Any),
            ["Reconstruction"] = new("{U}", MagicCardTypes.Sorcery, "artifact card", GraveyardReturnKind.Artifact),
            ["Ritual of Restoration"] = new("{W}", MagicCardTypes.Sorcery, "artifact card", GraveyardReturnKind.Artifact),
            ["Argivian Find"] = new("{W}", MagicCardTypes.Instant, "artifact or enchantment card", GraveyardReturnKind.ArtifactOrEnchantment),
            ["Call to Mind"] = new("{2}{U}", MagicCardTypes.Sorcery, "instant or sorcery card", GraveyardReturnKind.InstantOrSorcery),
            ["Relearn"] = new("{1}{U}{U}", MagicCardTypes.Sorcery, "instant or sorcery card", GraveyardReturnKind.InstantOrSorcery),
            ["Sage's Knowledge"] = new("{2}{U}", MagicCardTypes.Sorcery, "sorcery card", GraveyardReturnKind.Sorcery),
            ["Nature's Spiral"] = new("{1}{G}", MagicCardTypes.Sorcery, "permanent card", GraveyardReturnKind.Permanent),
            ["Revive"] = new("{1}{G}", MagicCardTypes.Sorcery, "green card", GraveyardReturnKind.Green,
                [("Eighth Edition", "276", "U"), ("Magic 2013", "187", "U"), ("Mercadian Masques", "262", "U"), ("Modern Masters 2017", "133", "C")]),
            ["Reborn Hope"] = new("{G}{W}", MagicCardTypes.Sorcery, "multicolored card", GraveyardReturnKind.Multicolored,
                [("Alara Reborn", "76", "U")]),
            ["Deja Vu"] = new("{2}{U}", MagicCardTypes.Sorcery, "sorcery card", GraveyardReturnKind.Sorcery,
                [("Portal", "53", "C")]),
            // The imported slot and name are historical keys for physical P02 #36.
            ["Dej  Vu"] = new("{2}{U}", MagicCardTypes.Sorcery, "sorcery card", GraveyardReturnKind.Sorcery,
                [("Portal Second Age", "35", "C")]),
        };

    [GeneratedRegex(@"\AReturn target (?:(?:artifact(?: or enchantment)?|instant(?: or sorcery)?|sorcery|permanent|enchantment|land) )?card\b", RegexOptions.IgnoreCase)]
    private static partial Regex GraveyardCardReturnPrefix();

    private static bool TryReadGraveyardCardReturn(CardDefinition definition, MagicMana.ManaCost? cost, out ICardAbility? ability)
    {
        ability = null;
        if ((!definition.HasType(MagicCardTypes.Instant) && !definition.HasType(MagicCardTypes.Sorcery))
            || !GraveyardReturnPrograms.ContainsKey(definition.Name) && !GraveyardCardReturnPrefix().IsMatch(definition.OracleText.Trim())) return false;
        if (!GraveyardReturnPrograms.TryGetValue(definition.Name, out var program)
            || definition.PrintedManaCost != program.Cost || !definition.Types.SequenceEqual(new[] { program.SpellType })) return true;
        var body = $"Return target {program.Subject} from your graveyard to your hand.";
        if (program.Printings is { } printings && (!printings.Contains((definition.SetCode, definition.CollectorNumber, definition.Rarity))
            || definition.Id != XmageCard.Slug(definition.Name) + "|" + XmageCard.Slug(definition.SetCode)
            || definition.OracleText != body || definition.RulesText != body || definition.Keywords.Count != 0
            || definition.Stats is not { Power: 0, Toughness: 0, Extra.Count: 0 })) return true;
        var text = definition.OracleText.Trim();
        // The observed pre-Battle reminder explains "permanent card"; it does not remove a card
        // type from today's rule. Never strip arbitrary parentheses or actual extra instructions.
        const string oldPermanentReminder = " (A permanent card is an artifact, creature, enchantment, land, or planeswalker card.)";
        if (!text.Equals(body, StringComparison.OrdinalIgnoreCase)
            && (program.Kind != GraveyardReturnKind.Permanent || !text.Equals(body + oldPermanentReminder, StringComparison.OrdinalIgnoreCase))) return true;

        var target = program.Kind == GraveyardReturnKind.Any ? MagicTargets.CardInOwnGraveyard
            : new TargetSpec($"target {program.Subject} in your graveyard", (state, chooser, id) =>
                MagicTargets.CardInOwnGraveyard.IsLegalTarget(state, id, chooser)
                && (program.Printings is null || state.Cards.TryGet(id) is { IsToken: false } card && card.Owner == chooser)
                && MatchesGraveyardReturnKind(state, id, program.Kind));
        ability = new ActivatedAbility($"{definition.Id}:spell", $"Cast {definition.Name}",
            new ICost[] { new MagicManaCost(cost ?? new MagicMana.ManaCost(definition.ManaValue, Array.Empty<MagicColors>())) },
            new ITargetSpec[] { target }, new IEffect[] { new ReturnToHandEffect { ToController = true } }, definition.OracleText);
        return true;
    }

    private static bool MatchesGraveyardReturnKind(MatchState state, CardInstanceId id, GraveyardReturnKind kind)
    {
        var definition = state.Cards.GetDefinition(id);
        return kind switch
        {
            GraveyardReturnKind.Any => true,
            GraveyardReturnKind.Artifact => definition.HasType(MagicCardTypes.Artifact),
            GraveyardReturnKind.ArtifactOrEnchantment => definition.HasType(MagicCardTypes.Artifact) || definition.HasType(MagicCardTypes.Enchantment),
            GraveyardReturnKind.InstantOrSorcery => definition.HasType(MagicCardTypes.Instant) || definition.HasType(MagicCardTypes.Sorcery),
            GraveyardReturnKind.Sorcery => definition.HasType(MagicCardTypes.Sorcery),
            GraveyardReturnKind.Permanent => definition.Types.Any(type => type is MagicCardTypes.Artifact or MagicCardTypes.Creature
                or MagicCardTypes.Enchantment or MagicCardTypes.Land or MagicCardTypes.Planeswalker or MagicCardTypes.Battle),
            GraveyardReturnKind.Green => GraveyardCardColors(state, id, definition).Contains("green"),
            GraveyardReturnKind.Multicolored => GraveyardCardColors(state, id, definition).Count >= 2,
            _ => false,
        };
    }

    [GeneratedRegex(@"\{(?:[WUBRG]/[WUBRG](?:/P)?|[WUBRG]/P|[2C]/?[WUBRG]|[WUBRG][WUBRG]P?|[WUBRG]P)\}",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CompositeGraveyardManaSymbol();

    private static HashSet<string> GraveyardCardColors(MatchState state, CardInstanceId id, CardDefinition definition)
    {
        if (MagicRules.HasBlockingKeyword(state, state.Cards.Get(id), MagicKeywords.Devoid)) return [];
        var colors = MagicRules.ProtectionSourceColors(state, id).ToHashSet(StringComparer.Ordinal);
        // ManaColors is a payment projection, which deliberately omits flexible symbols.
        // Read only missing colored components from the cost, never from rules text or identity.
        foreach (Match symbol in CompositeGraveyardManaSymbol().Matches(definition.PrintedManaCost ?? ""))
            foreach (var letter in symbol.Value)
                if ("WUBRG".Contains(char.ToUpperInvariant(letter)))
                    colors.Add(MagicKeywords.ProtectionColors.SymbolToName(letter.ToString()));
        return colors;
    }
}
