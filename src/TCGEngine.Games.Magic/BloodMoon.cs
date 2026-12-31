// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Nonbasic lands are Mountains." (Blood Moon, Magus of the Moon): a type-changing continuous effect in the
/// land layer - nonbasic lands lose their land types and abilities and are Mountains (MagicRules.LandTypes
/// replaces their mask; GetCurrentActivatedAbilities drops their printed and granted abilities, leaving the
/// intrinsic Mountain mana ability). Basic lands are untouched.
/// </summary>
internal static class BloodMoonStatics
{
    internal const string Line = "Nonbasic lands are Mountains.";

    internal sealed class BloodMoonEffect : IEffect
    {
        public string Id => "land_type:blood_moon";
        public string Describe() => Line;
    }

    internal static bool IsSource(CardDefinition definition) =>
        definition.OracleText.Split('$').Any(field => field.Trim() == Line);

    private static bool Matches(CardDefinition card) =>
        card.OracleText.Split('$') is var fields && fields.Length == 1 && fields[0].Trim() == Line
        && card.Keywords.Count == 0 && card.Stats.Extra.Count == 0;

    internal static ICardAbility? ReadSpell(CardDefinition card, MagicMana.ManaCost? cost) =>
        Matches(card)
            ? new ActivatedAbility(card.Id + ":spell", "Cast " + card.Name,
                [new MagicManaCost(cost ?? new MagicMana.ManaCost(card.ManaValue, Array.Empty<MagicColors>()))], [], [], card.OracleText)
            : null;

    internal static bool Accept(MagicCardPool pool, CardDefinition definition) => Matches(definition)
        && MagicCardPool.StaticEffectsOf(definition) is [BloodMoonEffect]
        && pool.GetAbilities(definition).Count == 0 && pool.GetTargetSpecs(definition).Count == 0
        && pool.SpellEntryOf(definition.Id) is ActivatedAbility
            { IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0, Targets.Count: 0, Effects.Count: 0 } spell
        && spell.Text == definition.OracleText;

    private static bool SourceActive(MatchState state, CardInstance source) =>
        MagicRules.HasPrintedAbilities(source) && state.TryGetPlayer(source.Controller, out var controller) && !controller.HasLost
        && MagicCardPool.StaticEffectsOf(state.Cards.GetDefinition(source.Id)).Any(effect => effect is BloodMoonEffect);

    internal static bool Active(MatchState state) => state.Battlefields.Any(source => SourceActive(state, source));

    /// <summary>Whether this permanent is a nonbasic land under a Blood Moon effect.</summary>
    internal static bool Affects(MatchState state, CardInstance card) =>
        card.Zone.Kind == ZoneKind.Battlefield && !card.IsFaceDown
        && state.Cards.GetDefinition(card.Id) is { } definition
        && definition.HasType(MagicCardTypes.Land) && !definition.HasType("Basic")
        && state.Battlefields.Any(source => SourceActive(state, source));
}

/// <summary>
/// "All Forests are 1/1 creatures that are still lands." (Living Lands) and "All Swamps are 1/1
/// black creatures that are still lands." (Kormus Bell): lands of the named basic type gain the
/// creature type and the printed base (MagicRules.BaseCreatureStat); they keep their land types
/// and intrinsic mana abilities. The colour word in the printed form is not applied separately:
/// a basic land type already fixes its colour (CR 305.6), so the animated land's colour is the
/// one its types give it either way.
/// </summary>
internal static partial class LivingLandsStatics
{
    internal const string Line = "All Forests are 1/1 creatures that are still lands.";

    [System.Text.RegularExpressions.GeneratedRegex(@"\AAll (?<lands>Plains|Islands|Swamps|Mountains|Forests|lands) are (?<p>\d{1,2})/(?<t>\d{1,2}) (?:(?<color>white|blue|black|red|green) )?creatures that are still lands\.\z", System.Text.RegularExpressions.RegexOptions.CultureInvariant)]
    private static partial System.Text.RegularExpressions.Regex FormLine();

    internal sealed class LivingLandsEffect : IEffect
    {
        public string Id => "land_type:living_lands";
        public string Describe() => Line;
    }

    /// <summary>The animated form a definition prints: its basic land type and base power/toughness.</summary>
    internal static (string LandType, int Power, int Toughness)? FormOf(CardDefinition definition)
    {
        foreach (var field in definition.OracleText.Split('$'))
            if (FormLine().Match(field.Trim()) is { Success: true } match
                && int.TryParse(match.Groups["p"].Value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var power)
                && int.TryParse(match.Groups["t"].Value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var toughness))
                return (match.Groups["lands"].Value switch
                {
                    "Plains" => MagicBasicLands.Plains,
                    "Islands" => MagicBasicLands.Island,
                    "Swamps" => MagicBasicLands.Swamp,
                    "Mountains" => MagicBasicLands.Mountain,
                    // "All lands are ... creatures that are still lands." (Living Plane): no land
                    // subtype gate (empty LandType means every land).
                    "lands" => "",
                    _ => MagicBasicLands.Forest,
                }, power, toughness);
        return null;
    }

    internal static bool IsLine(string line) => FormLine().IsMatch(line.Trim());

    internal static bool IsSource(CardDefinition definition) => FormOf(definition) is not null;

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
        && MagicCardPool.StaticEffectsOf(definition) is [LivingLandsEffect]
        && pool.GetAbilities(definition).Count == 0 && pool.GetTargetSpecs(definition).Count == 0
        && pool.SpellEntryOf(definition.Id) is ActivatedAbility
            { IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0, Targets.Count: 0, Effects.Count: 0 } spell
        && spell.Text == definition.OracleText;

    private static bool SourceActive(MatchState state, CardInstance source) =>
        MagicRules.HasPrintedAbilities(source) && state.TryGetPlayer(source.Controller, out var controller) && !controller.HasLost
        && MagicCardPool.StaticEffectsOf(state.Cards.GetDefinition(source.Id)).Any(effect => effect is LivingLandsEffect);

    internal static bool Active(MatchState state) => state.Battlefields.Any(source => SourceActive(state, source));

    /// <summary>The animated form applying to this land from an active source, if any.</summary>
    private static (int Power, int Toughness)? FormFor(MatchState state, CardInstance card)
    {
        if (card.Zone.Kind != ZoneKind.Battlefield || card.IsFaceDown) return null;
        foreach (var source in state.Battlefields)
            if (SourceActive(state, source)
                && FormOf(state.Cards.GetDefinition(source.Id)) is { } form
                && (form.LandType.Length == 0 || MagicRules.HasCurrentLandSubtype(state, card, form.LandType)))
                return (form.Power, form.Toughness);
        return null;
    }

    /// <summary>Whether this land is animated by Living Lands / Kormus Bell right now.</summary>
    internal static bool Applies(MatchState state, CardInstance card) => FormFor(state, card) is not null;

    /// <summary>The base power or toughness the animated form sets, or null when not animated.</summary>
    internal static int? BaseStat(MatchState state, CardInstance card, bool toughness) =>
        FormFor(state, card) is { } form ? toughness ? form.Toughness : form.Power : null;
}
