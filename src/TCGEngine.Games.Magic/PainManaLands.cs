// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class PainManaLands
{
    private static readonly IReadOnlyDictionary<string, (MagicColors First, MagicColors Second)> Pairs =
        new Dictionary<string, (MagicColors, MagicColors)>(StringComparer.Ordinal)
        {
            ["Adarkar Wastes"] = (MagicColors.White, MagicColors.Blue),
            ["Battlefield Forge"] = (MagicColors.Red, MagicColors.White),
            ["Brushland"] = (MagicColors.Green, MagicColors.White),
            ["Caves of Koilos"] = (MagicColors.White, MagicColors.Black),
            ["Karplusan Forest"] = (MagicColors.Red, MagicColors.Green),
            ["Llanowar Wastes"] = (MagicColors.Black, MagicColors.Green),
            ["Shivan Reef"] = (MagicColors.Blue, MagicColors.Red),
            ["Sulfurous Springs"] = (MagicColors.Black, MagicColors.Red),
            ["Underground River"] = (MagicColors.Blue, MagicColors.Black),
            ["Yavimaya Coast"] = (MagicColors.Green, MagicColors.Blue)
        };
    private static readonly IReadOnlyDictionary<string, (MagicColors First, MagicColors Second)> TappedPairs =
        new Dictionary<string, (MagicColors, MagicColors)>(StringComparer.Ordinal)
        {
            ["Caldera Lake"] = (MagicColors.Blue, MagicColors.Red),
            ["Pine Barrens"] = (MagicColors.Black, MagicColors.Green),
            ["Salt Flats"] = (MagicColors.White, MagicColors.Black),
            ["Scabland"] = (MagicColors.Red, MagicColors.White),
            ["Skyshroud Forest"] = (MagicColors.Green, MagicColors.Blue),
        };

    internal readonly record struct Program(MagicColors First, MagicColors Second, string FreeText, string PainText);

    internal static bool RequiresTappedEntry(string name) => TappedPairs.ContainsKey(name);
    internal static bool Knows(string name) => Pairs.ContainsKey(name) || RequiresTappedEntry(name);

    internal static Program? Read(string name, string text)
    {
        var tapped = TappedPairs.TryGetValue(name, out var pair);
        if (!tapped && !Pairs.TryGetValue(name, out pair)) return null;
        var fields = text.Trim().Split('$', StringSplitOptions.TrimEntries);
        var offset = tapped ? 1 : 0;
        if (fields.Length != offset + 2
            || tapped && !LandEntryRules.IsTappedClause(name, [MagicCardTypes.Land], fields[0])
            || fields[offset] is not ("{T}: Add {C}." or "{tap}: Add {C}.")) return null;
        var pattern = @"^(?:\{T\}|\{tap\}): Add \{" + pair.First.Letter() + @"\} or \{" + pair.Second.Letter()
            + @"\}\.\s+(?:" + Regex.Escape(name) + @"|This land) deals 1 damage to you\.$";
        return Regex.IsMatch(fields[offset + 1], pattern, RegexOptions.CultureInvariant)
            ? new Program(pair.First, pair.Second, fields[offset], fields[offset + 1]) : null;
    }
    internal static IReadOnlyList<ICardAbility>? ReadAbilities(XmageCard card)
    {
        if (card.ManaCost != "" || !card.Types.SequenceEqual(new[] { MagicCardTypes.Land }, StringComparer.Ordinal)
            || (RequiresTappedEntry(card.Name) && (card.Power.Length != 0 || card.Toughness.Length != 0 || card.Loyalty is not null))
            || Read(card.Name, card.OracleText) is not { } program) return null;
        return new ICardAbility[] {
            new ActivatedAbility(card.Id + ":tap_mana", "Add {C}", new ICost[] { new TapCost() }, Array.Empty<ITargetSpec>(),
                new IEffect[] { new AddManaEffect(MagicColors.Colorless) }, program.FreeText, isManaAbility: true),
            new ActivatedAbility(card.Id + ":tap_pain_mana", "Add colored mana and take 1 damage", new ICost[] { new TapCost() },
                Array.Empty<ITargetSpec>(), new IEffect[] { new PainManaEffect(program.First, program.Second) }, program.PainText, isManaAbility: true)
        };
    }
}

/// <summary>Produce fixed-quantity mana, then deal damage through the existing player-damage pipeline.</summary>
public sealed class PainManaEffect : EffectComponent
{
    public PainManaEffect(MagicColors first, MagicColors second) : this(first, second, 1, 1) { }

    public PainManaEffect(MagicColors first, MagicColors second, int amount, int damage)
        : this(first == second ? new[] { first } : new[] { first, second }, amount, damage) { }

    public PainManaEffect(IReadOnlyList<MagicColors> choices, int amount, int damage)
    {
        ArgumentNullException.ThrowIfNull(choices);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(amount);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(damage);
        var copy = choices.ToArray();
        if (copy.Length == 0 || copy.Length > 6 || copy.Distinct().Count() != copy.Length
            || copy.Any(color => !Enum.IsDefined(color))) throw new ArgumentException("Choose distinct defined mana types.", nameof(choices));
        Choices = Array.AsReadOnly(copy); Amount = amount; Damage = damage;
    }
    public IReadOnlyList<MagicColors> Choices { get; }
    public MagicColors First => Choices[0];
    public MagicColors Second => Choices.Count == 1 ? Choices[0] : Choices[1];
    public int Amount { get; }
    public int Damage { get; }
    public override string Id => Choices.Count > 2
        ? FormattableString.Invariant($"mana_pain_choice:{string.Join(':', Choices)}:{Amount}:{Damage}")
        : Amount == 1 && Damage == 1 ? $"mana_pain:{First}:{Second}"
            : FormattableString.Invariant($"mana_pain:{First}:{Second}:{Amount}:{Damage}");
    public override string Describe() => Choices.Count > 2 ? $"add {Amount} mana of one listed color, then deal {Damage} damage to you"
        : Amount == 1 && Damage == 1 && First != Second
        ? $"add {{{First.Letter()}}} or {{{Second.Letter()}}}, then deal 1 damage to you"
        : First == Second ? $"add {Amount} {{{First.Letter()}}}, then deal {Damage} damage to you"
        : $"add {Amount} {{{First.Letter()}}} or {{{Second.Letter()}}}, then deal {Damage} damage to you";
    public override void Resolve(EffectContext ctx)
    {
        var mode = ctx.ChosenModeOrEmpty(0);
        var chosen = Choices.Count == 1 && mode.Length == 0 ? First : Choices.Where(color => mode.Equals(color.ToString(), StringComparison.OrdinalIgnoreCase)
            || mode.Equals(color.Letter().ToString(), StringComparison.OrdinalIgnoreCase)).Select(color => (MagicColors?)color).FirstOrDefault();
        if (chosen is not { } color) throw new InvalidOperationException("Choose one printed painland color.");
        MagicMana.AddProduced(ctx.State, ctx.Controller, ctx.Resolution.Source, color, Amount, ctx.Runtime);
        new DamagePlayerEffect(Damage).Resolve(ctx);
    }
}
