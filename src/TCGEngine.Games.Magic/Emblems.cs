// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Emblems (CR 114): a player-level object with the text of the ability that made it, kept in
/// the command zone as a card instance so snapshots carry it like any other card. Its
/// definition is a runtime-registered synthetic card whose abilities are the emblem text read
/// by the ordinary interpreter; battlefield collectors that scan permanents (the death
/// watchers first) also scan these command-zone emblems.
/// </summary>
internal static partial class Emblems
{
    [GeneratedRegex(@"emblem with ""(?<text>[^""]+)""", RegexOptions.CultureInvariant)]
    private static partial Regex QuotedEmblem();

    [GeneratedRegex(@"\A(?:[A-Z][A-Za-z ]+?(?:--|\u2014) )?As this creature transforms into (?<face>.+?), you get an emblem with ""(?<text>[^""]+)""\.?\z", RegexOptions.CultureInvariant)]
    private static partial Regex TransformLine();

    internal static IEnumerable<string> TextsIn(string oracleText) =>
        QuotedEmblem().Matches(oracleText).Select(match => match.Groups["text"].Value);

    internal static string DefinitionIdFor(string text) =>
        "emblem#" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..16].ToLowerInvariant();

    internal static void EnsureRegistered(MagicCardPool pool, string text)
    {
        var definitionId = DefinitionIdFor(text);
        if (pool.HasRuntimeTokenDefinition(definitionId)) return;
        var synth = new XmageCard
        {
            Name = "Emblem",
            Variant = definitionId["emblem".Length..],
            Types = ["Emblem"],
            OracleText = text,
            ManaCost = string.Empty,
            Power = string.Empty,
            Toughness = string.Empty,
        };
        var abilities = OracleInterpreter.Read(synth).Abilities.ToArray();
        // Tokens the emblem text creates are registered with it (the RegisterAll dependency sweep).
        foreach (var effect in abilities.SelectMany(ability => ability.Effects))
            if (effect is IDeclaresCardDependency declares)
                foreach (var depId in declares.DefinitionIds)
                    if (!pool.HasRuntimeTokenDefinition(depId) && TokenDefinitionReader.Seen.TryGetValue(depId, out var spec))
                        pool.RegisterRuntimeToken(TokenRegistry.DefinitionOf(spec));
        pool.RegisterRuntimeToken(new CardDefinition
        {
            Id = definitionId,
            Name = "Emblem",
            OracleText = text,
            Types = ["Emblem"],
            Abilities = abilities,
            ManaColors = [],
            ManaValue = 0,
            PrintedManaCost = string.Empty,
            Extra = new Dictionary<string, System.Text.Json.JsonElement>(StringComparer.Ordinal)
            {
                ["token"] = System.Text.Json.JsonSerializer.SerializeToElement("true"),
                ["emblem"] = System.Text.Json.JsonSerializer.SerializeToElement("true"),
            },
        });
    }

    /// <summary>
    /// Whether an emblem text's triggers are collected from the command zone today: death
    /// watchers (MagicRules.DeathWatchers scans emblems) and any-player draw watchers
    /// (MagicRules.OnCardDrawn). Other emblem texts stay unread until their collectors scan
    /// emblems too, so a card is never counted supported on an inert emblem.
    /// </summary>
    internal static bool FunctionsOnEmblem(string text)
    {
        var synth = new XmageCard
        {
            Name = "Emblem",
            Variant = "#gate",
            Types = ["Emblem"],
            OracleText = text,
            ManaCost = string.Empty,
            Power = string.Empty,
            Toughness = string.Empty,
        };
        return OracleInterpreter.Read(synth).Abilities.OfType<TriggeredAbility>()
            .Any(ability => ability.Trigger is TriggerType.OnCreatureDied
                or TriggerType.OnTurnStart or TriggerType.OnTurnEnd or TriggerType.OnLifeGained
                // Draw and cast emblems are collected only in the any-player shapes
                // (MagicRules.OnCardDrawn and the cast hook scan exactly those heads).
                || ability.Trigger == TriggerType.OnCardDrawn
                && ability.Text.StartsWith(ExactTriggerFallback.AnyDrawHead, StringComparison.Ordinal)
                || ability.Trigger == TriggerType.OnSpellCast
                && (ability.Text.StartsWith("Whenever a player casts a spell, ", StringComparison.Ordinal)
                    || ability.Conditions.OfType<SpellCasterCondition>().Any(condition => condition.Watcher == SpellCastWatcher.You)
                    && ability.Conditions.OfType<CastSpellFilterCondition>().Any())
                // Combat-damage watchers are collected in the creature-you-control shape.
                || ability.Trigger == TriggerType.OnDealtDamageToPlayer
                && (ability.Text.StartsWith("Whenever a creature you control deals combat damage to a player, ", StringComparison.Ordinal)
                    || ability.Text.StartsWith(LolthEmblemTriggers.Head, StringComparison.Ordinal))
                // End-of-first-combat emblems are collected manually at the first combat's end.
                || ability.Trigger == TriggerType.OnEndOfCombat
                && ability.Text.StartsWith(ZarielEmblemTriggers.Head, StringComparison.Ordinal))
            // Static emblems ("Creatures you control get +2/+2 and have vigilance...") apply
            // through the static-grant scan of command-zone emblems.
            || StaticCreatureGrants.Of(text, "Emblem").Count > 0
            // Life-floor emblems apply through LifeFloorStatics' command-zone scan.
            || LifeFloorStatics.IsLine(text)
            // Retrace-grant emblems apply through Retrace.HasFor's command-zone scan.
            || text.Trim() == Retrace.EmblemGrantText
            // Storm-grant emblems apply through Storm.HasEmblemGrant in the cast hook.
            || text.Trim() == Storm.EmblemGrantText;
    }

    /// <summary>Whether a card instance is an emblem (command-zone synthetic definition).</summary>
    internal static bool IsEmblem(CardDefinition definition) =>
        definition.Extra.TryGetValue("emblem", out var emblem) && emblem.ValueKind is System.Text.Json.JsonValueKind.String
            && emblem.GetString() == "true";

    /// <summary>The emblem text a transforming face grants as it is turned face up, if any.</summary>
    internal static string? TransformTextOf(CardDefinition face) =>
        face.OracleText.Split('$')
            .Select(field => TransformLine().Match(field.Trim()))
            .FirstOrDefault(match => match.Success
                && (match.Groups["face"].Value == face.Name || match.Groups["face"].Value == "this creature")) is { } line
            ? line.Groups["text"].Value : null;

    /// <summary>Whether a line is a transform-emblem grant (consumed by TransformSelfEffect, not an ability).</summary>
    internal static bool IsTransformLine(string line, string faceName) =>
        TransformLine().Match(line.Trim()) is { Success: true } match
        && (match.Groups["face"].Value == faceName || match.Groups["face"].Value == "this creature");

    internal static void Grant(MatchState state, IEffectRuntime runtime, PlayerId player, string text)
    {
        var emblem = runtime.CreateToken(DefinitionIdFor(text), player, ZoneId.Of(ZoneKind.CommandZone, player));
        runtime.Log($"{player} gets an emblem: \"{text}\"");
        _ = state;
        _ = emblem;
    }
}

/// <summary>"You get an emblem with \"...\"" / "Target opponent gets an emblem with \"...\"":
/// the named player gains the emblem (registered by TokenRegistry's scan of the source text).</summary>
internal sealed class GetEmblemEffect(string text, bool targetOpponent) : EffectComponent
{
    internal string Text { get; } = text;
    internal bool TargetOpponent { get; } = targetOpponent;

    public override string Id => $"get-emblem:{(TargetOpponent ? "opponent" : "self")}:{Emblems.DefinitionIdFor(Text)}";
    public override string Describe() => TargetOpponent ? "target opponent gets an emblem" : "you get an emblem";

    public override void Resolve(EffectContext context)
    {
        var player = TargetOpponent ? context.PlayerTargetOrNull(0)?.Id : context.Controller;
        if (player is { } recipient && context.State.TryGetPlayer(recipient, out var target) && !target.HasLost)
            Emblems.Grant(context.State, context.Runtime, recipient, Text);
    }
}
