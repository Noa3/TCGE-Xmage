// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>A deliberately finite mapping of audited printed text to executable recipes.</summary>
internal static class CardManifestAdmission
{
    private const string Text = "Destroy target nonblack creature.";
    private static readonly JsonSerializerOptions Options = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    // This is code-owned evidence, not a second reading of a candidate manifest.
    private static readonly ManifestAbility DoomBlade = new()
    {
        Kind = "spell", Covers = Text,
        Targets = [new ManifestTarget { Filter = new ManifestPredicate { All = [
            new ManifestPredicate { IsA = ["creature"] },
            new ManifestPredicate { Not = new ManifestPredicate { IsColor = ["black"] } },
        ] } }],
        Effects = [new ManifestEffect { Kind = "destroy-target" }],
    };

    private const string TerrorText = "Destroy target nonartifact, nonblack creature. It can't be regenerated.";
    private static readonly ManifestAbility Terror = new()
    {
        Kind = "spell", Covers = TerrorText,
        Targets = [new ManifestTarget { Filter = new ManifestPredicate { All = [
            new ManifestPredicate { IsA = ["creature"] },
            new ManifestPredicate { Not = new ManifestPredicate { IsA = ["artifact"] } },
            new ManifestPredicate { Not = new ManifestPredicate { IsColor = ["black"] } },
        ] } }],
        Effects = [new ManifestEffect
        {
            Kind = "destroy-target",
            Args = new Dictionary<string, JsonElement> { ["no-regenerate"] = JsonSerializer.SerializeToElement(true) },
        }],
    };

    private static bool AcceptTerror(CardManifest manifest, CardDefinition definition)
    {
        // Bind the exact legacy slot and rarity independently of the manifest's printing claim.
        (string? Slot, string? Rarity) printing = definition.SetCode switch
        {
            "Battle Royale Box Set" => ("87", "C"),
            "Beatdown Box Set" => ("33", "C"),
            "Classic Sixth Edition" => ("160", "C"),
            "Fifth Edition" => ("58", "C"),
            "Fourth Edition" => ("48", "C"),
            "Friday Night Magic" => ("2", "U"),
            "Limited Edition Alpha" => ("39", "C"),
            "Limited Edition Beta" => ("39", "C"),
            "Magic Player Rewards" => ("5", "Special"),
            "Masters Edition IV" => ("99", "C"),
            "Mirrodin" => ("79", "C"),
            "Revised Edition" => ("40", "C"),
            "Starter 2000" => ("111", "C"),
            "Tenth Edition" => ("182", "C"),
            "Unlimited Edition" => ("39", "C"),
            _ => default,
        };
        if (manifest.Name != "Terror" || definition.Name != "Terror" || printing.Slot is null
            || (definition.CollectorNumber, definition.Rarity) != printing || definition.Id != "terror|" + XmageCard.Slug(definition.SetCode!)
            || definition.OracleText != TerrorText || definition.RulesText != TerrorText || definition.PrintedManaCost != "{1}{B}"
            || definition.ManaValue != 1 || definition.ManaColors is not [var color]
            || !(string.Equals(color, "B", StringComparison.OrdinalIgnoreCase)
                || string.Equals(color, "Black", StringComparison.OrdinalIgnoreCase))
            || definition.Costs is not [MagicManaCost { Cost: { Value: 0, Colors: [MagicColors.Black] } }]
            || definition.Types is not ["Instant"] || definition.Keywords is not { Count: 0 }
            || definition.Tags is not { Count: 0 } || definition.Abilities is not { Count: 0 }
            || definition.Extra is not { Count: 1 } || !definition.Extra.TryGetValue("setName", out var set)
            || set.ValueKind != JsonValueKind.String || set.GetString() != definition.SetCode
            || manifest.ForPrintings is not { Count: > 0 } printings || printings.Any(string.IsNullOrWhiteSpace)
            || !printings.Contains(definition.Id, StringComparer.Ordinal)
            || manifest.Unmodelled is { Count: > 0 } || manifest.DefinitionKeywords is { Count: > 0 }
            || manifest.Abilities is not [var ability]) return false;
        return JsonNode.DeepEquals(JsonSerializer.SerializeToNode(ability, Options), JsonSerializer.SerializeToNode(Terror, Options));
    }

    private const string RhoxText = "When Rhox Meditant enters the battlefield, if you control a green permanent, draw a card.";
    private static readonly ManifestAbility Rhox = new()
    {
        Kind = "triggered", Covers = RhoxText,
        Trigger = new ManifestTrigger { Event = "OnEnterBattlefield",
            InterveningIfControllerControlsPermanent = new ManifestPredicate { IsColor = ["green"] } },
        Effects = [new ManifestEffect { Kind = "draw" }],
    };

    private static bool AcceptRhox(CardManifest manifest, CardDefinition definition)
    {
        if (manifest.Name != "Rhox Meditant" || definition.Name != manifest.Name
            || definition.Id != "rhox-meditant|conflux" || definition.SetCode != "Conflux"
            || definition.CollectorNumber != "16" || definition.OracleText != RhoxText
            || definition.RulesText != RhoxText || definition.PrintedManaCost != "{3}{W}"
            || definition.ManaValue != 3 || definition.ManaColors is not { Count: 1 }
            || !(definition.ManaColors[0].Equals("W", StringComparison.OrdinalIgnoreCase)
                || definition.ManaColors[0].Equals("White", StringComparison.OrdinalIgnoreCase))
            || definition.Costs is not { Count: 1 } || definition.Costs[0] is not MagicManaCost cost
            || cost.Cost.Value != 2 || cost.Cost.Colors is not { Count: 1 }
            || cost.Cost.Colors[0] != MagicColors.White
            || definition.Stats.Power != 2 || definition.Stats.Toughness != 4
            || !definition.Types.SequenceEqual(["Creature", "Rhino Monk"], StringComparer.Ordinal)
            || definition.Keywords is not { Count: 0 } || definition.Tags is not { Count: 0 }
            || definition.Abilities is not { Count: 0 }
            || definition.Extra is not { Count: 3 }
            || !definition.Extra.TryGetValue("setName", out var set) || set.GetString() != "Conflux"
            || !definition.Extra.TryGetValue("printedPower", out var power) || power.GetString() != "2"
            || !definition.Extra.TryGetValue("printedToughness", out var toughness) || toughness.GetString() != "4"
            || manifest.ForPrintings is not ["rhox-meditant|conflux"]
            || manifest.Unmodelled is { Count: > 0 } || manifest.DefinitionKeywords is { Count: > 0 }
            || manifest.Abilities is not [var ability]) return false;
        return JsonNode.DeepEquals(JsonSerializer.SerializeToNode(ability, Options), JsonSerializer.SerializeToNode(Rhox, Options));
    }

    public static bool Accept(CardManifest manifest, CardDefinition definition, out string gap)
    {
        gap = "Manifest coverage is unverified for this printing or recipe; interpreter fallback used.";
        if (AcceptRhox(manifest, definition)) { gap = string.Empty; return true; }
        if (manifest.Name == "Terror")
        {
            if (!AcceptTerror(manifest, definition)) return false;
            gap = string.Empty;
            return true;
        }
        if (manifest.Name != "Doom Blade" || definition.Name != manifest.Name
            || definition.OracleText != Text || definition.RulesText != Text || definition.PrintedManaCost != "{1}{B}"
            || definition.ManaValue != 1 || definition.ManaColors is not { Count: 1 }
            || !(string.Equals(definition.ManaColors[0], "B", StringComparison.OrdinalIgnoreCase)
                || string.Equals(definition.ManaColors[0], "Black", StringComparison.OrdinalIgnoreCase))
            || definition.Costs is not { Count: 1 } || definition.Costs[0] is not MagicManaCost cost
            || cost.Cost.Value != 0 || cost.Cost.Colors is not { Count: 1 }
            || cost.Cost.Colors[0] != MagicColors.Black
            || definition.Keywords is not { Count: 0 } || definition.Tags is not { Count: 0 }
            || definition.Abilities is not { Count: 0 } || definition.Extra is not { Count: 1 }
            || !definition.Extra.TryGetValue("setName", out var setName)
            || setName.ValueKind != JsonValueKind.String || setName.GetString() != definition.SetCode
            || string.IsNullOrWhiteSpace(definition.SetCode) || string.IsNullOrWhiteSpace(definition.CollectorNumber)
            || definition.Types is not { Count: 1 } || definition.Types[0] != "Instant"
            || definition.Id is null || !definition.Id.StartsWith("doom-blade|", StringComparison.Ordinal)
            || definition.Id.Length == "doom-blade|".Length
            || !(definition.Id == "doom-blade|" + XmageCard.Slug(definition.SetCode)
                || definition.Id.StartsWith("doom-blade|" + XmageCard.Slug(definition.SetCode) + "#", StringComparison.Ordinal))
            || manifest.Unmodelled is { Count: > 0 } || manifest.DefinitionKeywords is { Count: > 0 }
            || manifest.Abilities is not { Count: 1 } || manifest.Abilities[0] is not { } ability
            || ability.Costs is null || ability.Targets is null || ability.Effects is null)
            return false;

        if (manifest.ForPrintings is { } printings)
        {
            if (printings.Count == 0 || printings.Any(string.IsNullOrWhiteSpace)
                || !printings.Any(p => CardManifestLoader.MatchesPrinting(p, definition.Id)))
                return false;
        }

        // Serialize the complete effective object graph, including defaults and extension leaves.
        // Any additional effect argument, condition, target, cost or predicate changes the tree.
        var candidate = JsonSerializer.SerializeToNode(ability, Options);
        var expected = JsonSerializer.SerializeToNode(DoomBlade, Options);
        if (!JsonNode.DeepEquals(candidate, expected))
            return false;
        gap = string.Empty;
        return true;
    }
}
