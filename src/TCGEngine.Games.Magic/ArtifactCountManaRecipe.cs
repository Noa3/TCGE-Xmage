// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Complete printed mana programs gated by the current number of controlled artifacts.</summary>
internal static class ArtifactCountManaRecipe
{
    private const string Opal = "Mox Opal", Spire = "Spire of Industry";
    internal const string ColoredSuffix = ":artifact_mana";
    private const string ColorlessSuffix = ":tap_mana";
    private const string SpireCost = "{T}, Pay 1 life";

    internal static bool Knows(string name) => name is Opal or Spire;
    internal static bool IsSpire(string name) => name == Spire;

    private static bool MatchesDefinition(string name, IReadOnlyList<string> types, string? price) => name switch
    {
        Opal => types is ["Legendary", MagicCardTypes.Artifact] && price == "{0}",
        Spire => types is [MagicCardTypes.Land] && price == string.Empty,
        _ => false,
    };

    private static string[]? ReadFields(string name, string text)
    {
        const string opalInstruction = ": Add one mana of any color. Activate ";
        const string metalcraft = "only if you control three or more artifacts.";
        if (name == Opal)
        {
            return text is "Metalcraft - {tap}" + opalInstruction + "this ability " + metalcraft
                or "Metalcraft — {T}" + opalInstruction + "this ability " + metalcraft
                or "Metalcraft — {T}" + opalInstruction + metalcraft ? [text] : null;
        }

        const string spireInstruction = SpireCost + ": Add one mana of any color. Activate ";
        const string artifact = "only if you control an artifact.";
        var fields = text.Split('$', StringSplitOptions.TrimEntries);
        return name == Spire && fields is ["{T}: Add {C}.", spireInstruction + artifact or spireInstruction + "this ability " + artifact]
            ? fields : null;
    }

    internal static OracleInterpreter.Result Read(XmageCard card)
    {
        if (!MatchesDefinition(card.Name, card.Types, card.ManaCost) || card.Power.Length != 0
            || card.Toughness.Length != 0 || card.Loyalty is not null || ReadFields(card.Name, card.OracleText) is not { } fields)
            return new([], [card.OracleText], []);

        var spire = IsSpire(card.Name);
        ICost[] costs = spire ? [new TapCost(), new LifeCost(1)] : [new TapCost()];
        // The paid action caption uses the literal printed cost, not a free-mana symbol shortcut.
        var colored = new ActivatedAbility(card.Id + ColoredSuffix, spire ? SpireCost + ":" : "Tap for mana", costs, [],
            [new AddAnyManaEffect()], fields[^1], activation: [new ControlledArtifacts(spire ? 1 : 3)], isManaAbility: true);
        return spire ? new([
            new ActivatedAbility(card.Id + ColorlessSuffix, "Tap for mana", [new TapCost()], [],
                [new AddManaEffect(MagicColors.Colorless)], fields[0], isManaAbility: true),
            colored,
        ], [], []) : new([colored], [], []);
    }

    internal static bool Accept(MagicCardPool pool, CardDefinition card)
    {
        if (!MatchesDefinition(card.Name, card.Types, card.PrintedManaCost) || card.ManaValue != 0 || card.Costs.Count != 0
            || card.ManaColors.Count != 0 || card.Keywords.Count != 0 || card.Stats is not { Power: 0, Toughness: 0, Extra.Count: 0 }
            || card.RulesText != card.OracleText || MagicCardPool.StaticEffectsOf(card).Count != 0
            || pool.GetManaCost(card).TotalRequired != 0 || pool.GetTargetSpecs(card).Count != 0
            || pool.CostsEntryOf(card.Id).Count != 0 || pool.TargetsEntryOf(card.Id).Count != 0 || pool.SpellEntryOf(card.Id) is not null
            || ReadFields(card.Name, card.OracleText) is not { } fields)
            return false;

        var abilities = pool.GetAbilities(card);
        if (IsSpire(card.Name))
            return abilities is [ActivatedAbility free, ActivatedAbility paid] && free.Id == card.Id + ColorlessSuffix
                && free.Text == fields[0] && free is { IsManaAbility: true, CanActivateOnSelf: true, Targets.Count: 0,
                    Activation.Count: 0, Costs: [TapCost], Effects: [AddManaEffect { Color: MagicColors.Colorless, Amount: 1 }] }
                && paid.Costs is [TapCost, LifeCost { LifeAmount: 1 }] && MatchesColored(paid, 1);
        return abilities is [ActivatedAbility opal] && opal.Costs is [TapCost] && MatchesColored(opal, 3);

        bool MatchesColored(ActivatedAbility ability, int minimum) => ability.Id == card.Id + ColoredSuffix
            && ability.Text == fields[^1] && ability is { IsManaAbility: true, CanActivateOnSelf: true, Targets.Count: 0,
                Activation: [ControlledArtifacts count], Effects: [AddAnyManaEffect { Amount: 1 } output] }
            && count.Minimum == minimum && output.Choices.SequenceEqual(AddAnyManaEffect.AllColours);
    }

    private sealed record ControlledArtifacts(int Minimum) : ICondition
    {
        public bool IsMet(EffectContext context)
        {
            var count = 0;
            foreach (var card in context.State.Battlefields)
                if (card.Controller == context.Controller && MagicRules.HasCurrentType(context.State, card.Id, MagicCardTypes.Artifact)
                    && ++count >= Minimum) return true;
            return false;
        }

        public string Describe() => Minimum == 1 ? "you control an artifact" : $"you control at least {Minimum} artifacts";
    }
}
