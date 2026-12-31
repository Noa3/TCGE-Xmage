// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Distinct free colorless mana and colored mana with a one-step untap restriction.</summary>
internal static class TempestSkipUntapLandRecipe
{
    private const string FreeSuffix = ":tap_mana";
    private const string ColoredSuffix = ":tap_skip_untap_mana";
    private static readonly IReadOnlyDictionary<string, (MagicColors First, MagicColors Second)> Pairs =
        new Dictionary<string, (MagicColors, MagicColors)>(StringComparer.Ordinal)
        {
            ["Cinder Marsh"] = (MagicColors.Black, MagicColors.Red),
            ["Mogg Hollows"] = (MagicColors.Red, MagicColors.Green),
            ["Rootwater Depths"] = (MagicColors.Blue, MagicColors.Black),
            ["Thalakos Lowlands"] = (MagicColors.White, MagicColors.Blue),
            ["Vec Townships"] = (MagicColors.Green, MagicColors.White),
            // The Champions of Kamigawa cycle prints the same two lines (colorless, then the
            // restricted pair) as a single-field oracle each.
            ["Cloudcrest Lake"] = (MagicColors.White, MagicColors.Blue),
            ["Lantern-Lit Graveyard"] = (MagicColors.Black, MagicColors.Red),
            ["Pinecrest Ridge"] = (MagicColors.Red, MagicColors.Green),
            ["Tranquil Garden"] = (MagicColors.Green, MagicColors.White),
            ["Waterveil Cavern"] = (MagicColors.Blue, MagicColors.Black),
        };

    internal static bool Knows(string name) => Pairs.ContainsKey(name);
    internal static bool IsColorless(ActivatedAbility ability) => ability.Id.EndsWith(FreeSuffix, StringComparison.Ordinal);

    private static bool TryRead(string name, IReadOnlyList<string> types, string oracle,
        out (MagicColors First, MagicColors Second) pair, out string free, out string colored)
    {
        free = colored = string.Empty;
        if (!Pairs.TryGetValue(name, out pair) || types is not [MagicCardTypes.Land]) return false;
        if (oracle.Split('$', StringSplitOptions.TrimEntries) is not [var plain, var special]) return false;
        var tap = plain switch { "{T}: Add {C}." => "{T}", "{tap}: Add {C}." => "{tap}", _ => null };
        if (tap is null) return false;
        var production = $"{tap}: Add {{{pair.First.Letter()}}} or {{{pair.Second.Letter()}}}. ";
        const string duration = " doesn't untap during your next untap step.";
        if (special != production + name + duration && special != production + "This land" + duration) return false;
        free = plain; colored = special;
        return true;
    }

    internal static OracleInterpreter.Result Read(XmageCard card)
    {
        if (card.ManaCost.Length != 0 || card.Power.Length != 0 || card.Toughness.Length != 0 || card.Loyalty is not null
            || !TryRead(card.Name, card.Types, card.OracleText, out var pair, out var free, out var colored))
            return new OracleInterpreter.Result([], [card.OracleText], []);
        return new OracleInterpreter.Result([
            new ActivatedAbility(card.Id + FreeSuffix, "Add {C}", [new TapCost()], [],
                [new AddManaEffect(MagicColors.Colorless)], free, isManaAbility: true),
            new ActivatedAbility(card.Id + ColoredSuffix, "Add mana", [new TapCost()], [],
                [new AddNextUntapRestrictedManaEffect(pair.First, pair.Second)], colored, isManaAbility: true),
        ], [], []);
    }

    internal static bool Accept(MagicCardPool pool, CardDefinition card) =>
        card.PrintedManaCost == string.Empty && card.ManaValue == 0 && card.Costs.Count == 0
        && card.ManaColors.Count == 0 && card.Keywords.Count == 0 && card.RulesText == card.OracleText
        && card.Stats.Power == 0 && card.Stats.Toughness == 0 && card.Stats.Extra.Count == 0
        && TryRead(card.Name, card.Types, card.OracleText, out var pair, out var free, out var colored)
        && MagicCardPool.StaticEffectsOf(card).Count == 0 && pool.CostsEntryOf(card.Id).Count == 0
        && pool.TargetsEntryOf(card.Id).Count == 0 && pool.GetTargetSpecs(card).Count == 0 && pool.SpellEntryOf(card.Id) is null
        && pool.GetAbilities(card) is [ActivatedAbility plain, ActivatedAbility special]
        && MatchesTapMana(plain, card.Id + FreeSuffix, free)
        && plain.Effects is [AddManaEffect { Color: MagicColors.Colorless, Amount: 1 }]
        && MatchesTapMana(special, card.Id + ColoredSuffix, colored)
        && special.Effects is [AddNextUntapRestrictedManaEffect effect] && effect.First == pair.First && effect.Second == pair.Second;

    private static bool MatchesTapMana(ActivatedAbility ability, string id, string text) =>
        ability.Id == id && ability.Text == text && ability.IsManaAbility && ability.CanActivateOnSelf
        && ability.Costs is [TapCost] && ability.Targets.Count == 0 && ability.Activation.Count == 0;
}

internal sealed class AddNextUntapRestrictedManaEffect(MagicColors first, MagicColors second) : EffectComponent
{
    internal MagicColors First => first;
    internal MagicColors Second => second;
    public override string Id => "add-mana-skip-next-untap";
    public override string Describe() => $"add {First} or {Second} mana; the source won't untap during your next untap step";

    public override void Resolve(EffectContext ctx)
    {
        var mode = ctx.ChosenModeOrEmpty(0);
        var color = Matches(First) ? First : Matches(Second) ? Second
            : throw new InvalidOperationException("The mana activation has no valid color.");
        new AddManaEffect(color).Resolve(ctx);
        NextUntapRestriction.Apply(ctx.State.Cards.Get(ctx.Resolution.Source), ctx.Controller);

        bool Matches(MagicColors candidate) => mode.Equals(candidate.ToString(), StringComparison.OrdinalIgnoreCase)
            || mode.Equals(candidate.Letter().ToString(), StringComparison.OrdinalIgnoreCase);
    }
}

internal static class NextUntapRestriction
{
    internal const string Kind = "magic.next-untap-restriction";
    internal const string SleepKind = "magic.sleep-next-untap";
    internal static bool IsKind(string? kind) => kind is Kind or SleepKind;
    internal static string PlayerKey(PlayerId player) => player.Value.ToString(CultureInfo.InvariantCulture);

    internal static void Apply(CardInstance card, PlayerId player, string kind = Kind)
    {
        // The designated player's step is fixed, independent of later changes of control.
        var mark = new TurnBoundEffect(kind, PlayerKey(player), null);
        if (!card.TurnBound.Contains(mark)) card.TurnBound.Add(mark);
    }

    internal static bool Consume(CardInstance card, string playerKey) =>
        card.TurnBound.RemoveAll(effect => IsKind(effect.Kind) && effect.Keyword == playerKey) != 0;
}
