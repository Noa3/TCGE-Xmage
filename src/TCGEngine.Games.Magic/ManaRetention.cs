// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "Until end of turn, this mana doesn't empty / you don't lose this mana as steps and phases end" and the static
/// "Mana pools don't empty as steps and phases end" rules. Retained mana lives in dedicated pool keys that
/// <see cref="MagicMana.EmptyAllPools"/> skips at step/phase boundaries and clears at end of turn.
/// </summary>
internal static partial class ManaRetention
{
    private const string AllTurnKey = "magic.retain-mana-all-turn";
    private const string ColorTurnPrefix = "magic.retain-mana-color-turn:";

    [GeneratedRegex(@"\AMana pools don't empty as steps and phases end\.?\z", RegexOptions.CultureInvariant)]
    private static partial Regex AllLine();

    [GeneratedRegex(@"\A(?:You don't lose unspent (?<color>white|blue|black|red|green) mana|(?<color2>White|Blue|Black|Red|Green) mana doesn't empty from your mana pool) as steps and phases end\.?\z",
        RegexOptions.CultureInvariant)]
    private static partial Regex ColorLine();

    internal static bool IsStaticLine(string line) => AllLine().IsMatch(line.Trim()) || ColorLine().IsMatch(line.Trim());

    internal static bool HasStatic(CardDefinition definition) =>
        definition.OracleText.Split('$').Any(IsStaticLine);

    internal static void RetainColorUntilEndOfTurn(MatchState state, PlayerId player, MagicColors color) =>
        state.Player(player).Resources.Set(ColorTurnPrefix + color.Letter(), state.TurnNumber);

    internal static void RetainAllUntilEndOfTurn(MatchState state, PlayerId player) =>
        state.Player(player).Resources.Set(AllTurnKey, state.TurnNumber);

    private static MagicColors? ColorOf(string word) => word.ToLowerInvariant() switch
    {
        "white" => MagicColors.White,
        "blue" => MagicColors.Blue,
        "black" => MagicColors.Black,
        "red" => MagicColors.Red,
        "green" => MagicColors.Green,
        _ => null,
    };

    internal sealed record Retention(bool All, IReadOnlySet<MagicColors> Colors)
    {
        internal bool Retains(MagicColors? color) => All || color is { } c && Colors.Contains(c);
    }

    internal static Retention For(MatchState state, PlayerId player, bool endOfTurn)
    {
        var all = false;
        var colors = new HashSet<MagicColors>();
        foreach (var card in state.Battlefields)
        {
            if (card.IsFaceDown || card.PhasedOut) continue;
            var definition = state.Cards.GetDefinition(card.Id);
            foreach (var raw in definition.OracleText.Split('$'))
            {
                var line = raw.Trim();
                if (AllLine().IsMatch(line)) all = true;
                else if (ColorLine().Match(line) is { Success: true } match && card.Controller == player)
                {
                    var word = match.Groups["color"].Success ? match.Groups["color"].Value : match.Groups["color2"].Value;
                    if (ColorOf(word) is { } color) colors.Add(color);
                }
            }
        }
        if (!endOfTurn)
        {
            var resources = state.Player(player).Resources;
            if (resources[AllTurnKey] == state.TurnNumber) all = true;
            foreach (var color in MagicMana.ColoredSymbols)
                if (resources[ColorTurnPrefix + color.Letter()] == state.TurnNumber) colors.Add(color);
        }
        return new Retention(all, colors);
    }
}

/// <summary>Wraps mana-producing instructions so the mana they add is retained until end of turn.</summary>
internal sealed class RetainedManaEffect(IReadOnlyList<IEffect> inner) : EffectComponent
{
    internal IReadOnlyList<IEffect> Inner { get; } = inner;
    public override string Id => "retained-mana:" + string.Join("+", Inner.Select(effect => effect.Id));
    public override string Describe() => string.Join(", ", Inner.Select(effect => effect.Describe())) + "; this mana doesn't empty until end of turn";

    public override void Resolve(EffectContext context)
    {
        using var retain = MagicMana.Retaining();
        foreach (var effect in Inner) EffectExecutor.Execute(effect, context);
    }
}

/// <summary>"At the beginning of each player's upkeep, that player adds ... retained until end of turn" (Shizuko).</summary>
internal sealed class EventPlayerRetainedManaEffect(IReadOnlyList<AddManaEffect> mana) : EffectComponent, IEventPlayerEffect
{
    internal IReadOnlyList<AddManaEffect> Mana { get; } = mana;
    public override string Id => "event-player-retained-mana:" + string.Join("+", Mana.Select(effect => $"{effect.Color}:{effect.Amount}"));
    public override string Describe() => "that player adds retained mana";

    public override void Resolve(EffectContext context)
    {
        if (EventPlayer.Of(context) is not { } player) return;
        using var retain = MagicMana.Retaining();
        foreach (var effect in Mana)
            MagicMana.AddProduced(context.State, player, context.Resolution.Source, effect.Color, effect.Amount, context.Runtime);
    }
}
