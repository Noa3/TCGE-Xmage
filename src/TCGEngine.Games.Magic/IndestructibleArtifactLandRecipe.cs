// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>The ten tapped artifact Bridges and the untapped Darksteel Citadel.</summary>
internal static class IndestructibleArtifactLandRecipe
{
    private const string Citadel = "Darksteel Citadel";
    private const string ManaSuffix = ":tap_mana";
    private const string Keyword = "Indestructible";
    private const string CitadelReminder = "Indestructible (Effects that say \"destroy\" don't destroy this land.)";
    private const string LegacyCitadel = "Darksteel Citadel is indestructible. (\"Destroy\" effects and lethal damage don't destroy it.)";
    private static readonly IReadOnlyDictionary<string, (MagicColors First, MagicColors Second)> Bridges =
        new Dictionary<string, (MagicColors, MagicColors)>(StringComparer.Ordinal)
        {
            ["Darkmoss Bridge"] = (MagicColors.Black, MagicColors.Green),
            ["Drossforge Bridge"] = (MagicColors.Black, MagicColors.Red),
            ["Goldmire Bridge"] = (MagicColors.White, MagicColors.Black),
            ["Mistvault Bridge"] = (MagicColors.Blue, MagicColors.Black),
            ["Razortide Bridge"] = (MagicColors.White, MagicColors.Blue),
            ["Rustvale Bridge"] = (MagicColors.Red, MagicColors.White),
            ["Silverbluff Bridge"] = (MagicColors.Blue, MagicColors.Red),
            ["Slagwoods Bridge"] = (MagicColors.Red, MagicColors.Green),
            ["Tanglepool Bridge"] = (MagicColors.Green, MagicColors.Blue),
            ["Thornglint Bridge"] = (MagicColors.Green, MagicColors.White),
        };

    internal static bool Knows(string name) => name == Citadel || Bridges.ContainsKey(name);

    private static bool TryRead(string name, IReadOnlyList<string> types, string text,
        out (MagicColors First, MagicColors Second) colors, out string mana)
    {
        colors = default;
        mana = string.Empty;
        if (types is not [MagicCardTypes.Artifact, MagicCardTypes.Land]) return false;
        var fields = text.Split('$', StringSplitOptions.TrimEntries);
        if (name == Citadel)
        {
            if (fields is not [Keyword or CitadelReminder or LegacyCitadel, "{T}: Add {C}." or "{tap}: Add {C}."])
                return false;
            mana = fields[1];
            return true;
        }

        if (!Bridges.TryGetValue(name, out colors) || fields is not [var entry, Keyword, var ability]
            || !LandEntryRules.IsTappedClause(name, types, entry)
            || ability != $"{{T}}: Add {{{colors.First.Letter()}}} or {{{colors.Second.Letter()}}}.") return false;
        mana = ability;
        return true;
    }

    internal static OracleInterpreter.Result Read(XmageCard card)
    {
        if (card.ManaCost.Length != 0 || card.Power.Length != 0 || card.Toughness.Length != 0 || card.Loyalty is not null
            || !TryRead(card.Name, card.Types, card.OracleText, out var colors, out var mana))
            return new OracleInterpreter.Result([], [card.OracleText], []);
        IEffect effect = card.Name == Citadel
            ? new AddManaEffect(MagicColors.Colorless)
            : new AddManaOfEitherEffect(colors.First, colors.Second);
        return new OracleInterpreter.Result([
            new ActivatedAbility(card.Id + ManaSuffix, card.Name == Citadel ? "Add {C}" : "Add mana",
                [new TapCost()], [], [effect], mana, isManaAbility: true)
        ], [], [MagicKeywords.Indestructible]);
    }

    internal static bool Accept(MagicCardPool pool, CardDefinition definition) =>
        definition.PrintedManaCost == string.Empty && definition.ManaValue == 0 && definition.Costs.Count == 0
        && definition.ManaColors.Count == 0 && definition.Keywords is [MagicKeywords.Indestructible]
        && definition.Stats.Power == 0 && definition.Stats.Toughness == 0 && definition.Stats.Extra.Count == 0
        && definition.RulesText == definition.OracleText
        && TryRead(definition.Name, definition.Types, definition.OracleText, out var colors, out var mana)
        && MagicCardPool.StaticEffectsOf(definition).Count == 0 && pool.GetTargetSpecs(definition).Count == 0
        && pool.CostsEntryOf(definition.Id).Count == 0 && pool.TargetsEntryOf(definition.Id).Count == 0
        && pool.SpellEntryOf(definition.Id) is null
        && pool.GetAbilities(definition) is [ActivatedAbility ability]
        && ability.Id == definition.Id + ManaSuffix && ability.Text == mana && ability.IsManaAbility && ability.CanActivateOnSelf
        && ability.Targets.Count == 0 && ability.Activation.Count == 0 && ability.Costs is [TapCost]
        && (definition.Name == Citadel
            ? ability.Effects is [AddManaEffect { Color: MagicColors.Colorless, Amount: 1 }]
            : ability.Effects is [AddManaOfEitherEffect either] && either.First == colors.First && either.Second == colors.Second);
}
