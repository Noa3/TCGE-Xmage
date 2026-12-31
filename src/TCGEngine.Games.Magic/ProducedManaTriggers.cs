// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// The mana types a land produced when it was tapped for mana, recorded on the land for triggers that
/// care about that tap (Mana Flare doubles, CR 605.1b's triggered mana abilities modelled on the stack).
/// </summary>
internal static class ProducedMana
{
    internal const string Kind = "magic.produced-types";

    internal static Dictionary<string, int> Snapshot(MatchState state, PlayerId player) =>
        new(state.Player(player).Resources.Amounts, StringComparer.OrdinalIgnoreCase);

    /// <summary>Replaces the land's produced-types record with the colours the tap actually added.</summary>
    internal static void Record(MatchState state, CardInstance land, IReadOnlyDictionary<string, int> before)
    {
        var pools = state.Player(land.Controller).Resources;
        var produced = new SortedSet<char>();
        foreach (var (key, amount) in pools.Amounts)
            if (amount > before.GetValueOrDefault(key) && ColorOf(key) is { } color)
                produced.Add(color.Letter());
        land.TurnBound.RemoveAll(effect => effect.Kind == Kind);
        if (produced.Count > 0)
            land.TurnBound.Add(new TurnBoundEffect(Kind, string.Concat(produced), state.TurnNumber));
    }

    /// <summary>
    /// The colours the land last produced for mana. The tap that collected the trigger records them first;
    /// the fallback covers a restored snapshot whose record predates this mark: the land's basic subtypes.
    /// </summary>
    internal static IReadOnlyList<MagicColors> TypesOf(MatchState state, CardInstance land)
    {
        if (land.TurnBound.Where(effect => effect.Kind == Kind).Select(effect => effect.Keyword).FirstOrDefault() is { Length: > 0 } recorded)
            return recorded.Select(LetterOf).Where(color => color is not null).Select(color => color!.Value).ToArray();
        var definition = state.Cards.GetDefinition(land.Id);
        return MagicBasicLands.All.Where(subtype => definition.Types.Contains(subtype))
            .Select(subtype => MagicBasicLands.ColorOf(subtype)).ToArray();
    }

    private static MagicColors? LetterOf(char letter) => letter switch
    {
        'W' => MagicColors.White, 'U' => MagicColors.Blue, 'B' => MagicColors.Black,
        'R' => MagicColors.Red, 'G' => MagicColors.Green, 'C' => MagicColors.Colorless, _ => null,
    };

    internal static MagicColors? ColorOf(string key)
    {
        if (key.StartsWith("snow:", StringComparison.OrdinalIgnoreCase)) key = key["snow:".Length..];
        var plain = key.Split('|')[0];
        return MagicColorExtensions.FromResourceKey(plain);
    }
}

/// <summary>
/// "adds one mana of any type that land produced" (Mana Flare): the tapping player chooses among the
/// types that tap produced (recorded on the land); Overabundance's damage follows the mana (FollowUp).
/// </summary>
internal sealed class AddProducedTypeManaEffect(bool alsoDamage) : ResolutionChoiceEffect
{
    private CardInstanceId? _land;
    internal bool AlsoDamage { get; } = alsoDamage;
    public override string Id => AlsoDamage ? "add-produced-type-mana:damage" : "add-produced-type-mana";
    public override string Describe() => "add one mana of any type that land produced" + (AlsoDamage ? " and deals 1 damage to that player" : string.Empty);
    internal override bool AutoSingle => true;
    internal override string Prompt(MatchState state, PlayerId controller) => "Choose a type of mana that land produced.";

    internal override PlayerId? ChooserOf(MatchState state, AbilityResolution resolution)
    {
        _land = resolution.EventController?.Object is { IsValid: true } land ? land : null;
        return resolution.EventController?.Player is { } player && player.IsValid ? player : resolution.Controller;
    }

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source)
    {
        var landId = _land ?? source;
        if (state.Cards.TryGet(landId) is not { } land) return [];
        return [.. ProducedMana.TypesOf(state, land)
            .Select(color => new DecisionOption($"mana:{color.Letter()}", $"Add {{{color.Letter()}}}", landId))];
    }

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
    {
        if (selected is not [var choice] || !choice.StartsWith("mana:", StringComparison.Ordinal)) return;
        var color = choice["mana:".Length] switch
        {
            'W' => MagicColors.White, 'U' => MagicColors.Blue, 'B' => MagicColors.Black,
            'R' => MagicColors.Red, 'G' => MagicColors.Green, _ => MagicColors.Colorless,
        };
        MagicMana.AddProduced(state, controller, _land ?? default, color, 1, runtime);
    }

    internal override IReadOnlyList<IEffect> FollowUp(IReadOnlyList<string> selected) =>
        AlsoDamage ? [new EventPlayerDamageEffect(1)] : [];
}

/// <summary>"Whenever a player taps a land for mana, that player adds one mana ... of any type that land produced" (Mana Flare).</summary>
internal static partial class HeartbeatManaTriggers
{
    [GeneratedRegex(@"\AWhenever a player taps a land for mana, that player adds one mana (?:to their mana pool )?of any type that land produced(?:, and (?<src>.+?) deals 1 damage to that player)?\.\z",
        RegexOptions.CultureInvariant)]
    private static partial Regex Line();

    // Mirari's Wake: "Whenever you tap a land for mana, add one mana of any type that land
    // produced." (one printing misprints "amana"; the optional article covers both).
    [GeneratedRegex(@"\AWhenever you tap a land for mana, add one a?mana of any type that land produced\.\z",
        RegexOptions.CultureInvariant)]
    private static partial Regex YouLine();

    internal static bool IsLine(string line) => Line().IsMatch(line.Trim()) || YouLine().IsMatch(line.Trim());

    internal static TriggeredAbility? Read(XmageCard card, string line, int index)
    {
        if (YouLine().IsMatch(line.Trim()))
            return new TriggeredAbility($"{card.Id}:event{index}", "Whenever you tap a land for mana",
                TriggerType.OnTappedForMana, [], [], [new AddProducedTypeManaEffect(false)], line.Trim(),
                [new LandEventCondition("you", "land")], needsOnBattlefield: true, step: "");
        if (Line().Match(line.Trim()) is not { Success: true } match) return null;
        var alsoDamage = match.Groups["src"].Success && match.Groups["src"].Value == card.Name;
        if (match.Groups["src"].Success && !alsoDamage) return null;
        return new TriggeredAbility($"{card.Id}:event{index}", "Whenever a player taps a land for mana",
            TriggerType.OnTappedForMana, [], [], [new AddProducedTypeManaEffect(alsoDamage)], line.Trim(),
            [new LandEventCondition("a player", "land")], needsOnBattlefield: true, step: "");
    }

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability) =>
        ability is { Trigger: TriggerType.OnTappedForMana, NeedsOnBattlefield: true, Costs.Count: 0, Targets.Count: 0,
            Step.Length: 0, Conditions: [LandEventCondition] }
        && Read(new XmageCard { Name = definition.Name, Types = definition.Types, OracleText = definition.OracleText }, ability.Text, 0) is { } again
        && again.Effects.Count == ability.Effects.Count
        && again.Effects.Zip(ability.Effects).All(pair => pair.First.Id == pair.Second.Id);
}

/// <summary>
/// "Whenever enchanted land is tapped for mana, its controller adds ..." in its choice and counted forms
/// (Fertile Ground, Dawn's Reflection, Elvish Guidance): triggered abilities on the land-tap event whose
/// source is the Aura attached to that land. Fixed-symbol forms stay with LandManaAura's immediate path.
/// </summary>
internal static partial class EnchantedLandManaTriggers
{
    private const string Head = "Whenever enchanted land is tapped for mana, ";

    [GeneratedRegex(@"\s*(?:<i>)?\([^()]*\)(?:</i>)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex TrailingParenthetical();

    internal static string NormalizeBody(string body)
    {
        var text = body.Trim().TrimEnd('.').Trim();
        return TrailingParenthetical().Replace(text, string.Empty).Trim();
    }

    private static IReadOnlyList<IEffect>? EffectsOf(string body) => NormalizeBody(body) switch
    {
        "its controller adds one mana of any color to their mana pool" => [new AddAnyColorManaEffect(1)],
        "its controller adds an additional one mana of any color" => [new AddAnyColorManaEffect(1)],
        "its controller adds two mana in any combination of colors to their mana pool" => [new AddAnyColorManaEffect(2)],
        "its controller adds {G} to their mana pool for each Elf on the battlefield" => [new AddElfCountManaEffect()],
        _ => null,
    };

    internal static bool IsLine(string line) =>
        line.Trim().StartsWith(Head, StringComparison.Ordinal) && EffectsOf(line.Trim()[Head.Length..]) is not null;

    internal static TriggeredAbility? Read(XmageCard card, string line, int index)
    {
        var text = line.Trim();
        if (!text.StartsWith(Head, StringComparison.Ordinal) || EffectsOf(text[Head.Length..]) is not { } effects) return null;
        return new TriggeredAbility($"{card.Id}:event{index}", Head.TrimEnd(' ', ','), TriggerType.OnTappedForMana,
            [], [], effects, text, [new EnchantedLandManaCondition()], needsOnBattlefield: true, step: "");
    }

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability) =>
        ability is { Trigger: TriggerType.OnTappedForMana, NeedsOnBattlefield: true, Costs.Count: 0, Targets.Count: 0,
            Step.Length: 0, Conditions: [EnchantedLandManaCondition] }
        && Read(new XmageCard { Name = definition.Name, Types = definition.Types, OracleText = definition.OracleText }, ability.Text, 0) is { } again
        && again.Effects.Count == ability.Effects.Count
        && again.Effects.Zip(ability.Effects).All(pair => pair.First.Id == pair.Second.Id);
}

/// <summary>The tapped land is the one this Aura enchants.</summary>
internal sealed class EnchantedLandManaCondition : IEventAwareCondition
{
    public bool IsMet(EffectContext context) => false;
    public bool IsMetFor(EffectContext context, IReadOnlyList<CardInstanceId> subjects) =>
        subjects is [var land] && context.State.Cards.TryGet(context.Resolution.Source) is { } aura && aura.AttachedTo == land;
    public string Describe() => "the enchanted land was tapped for mana";
}

/// <summary>"adds one/two mana of any color / in any combination": the land's controller chooses the colour(s) as the trigger resolves.</summary>
internal sealed class AddAnyColorManaEffect(int amount, bool optional = false, IReadOnlyList<IEffect>? then = null) : ResolutionChoiceEffect
{
    private CardInstanceId? _land;
    internal int Amount { get; } = amount;
    internal bool Optional { get; } = optional;
    internal IReadOnlyList<IEffect> Then { get; } = then ?? [];
    public override string Id => $"add-any-color-mana:{Amount}" + (Optional ? ":may" : "")
        + (Then.Count == 0 ? "" : ":then:" + string.Join("+", Then.Select(effect => effect.Id)));
    public override string Describe() => (Optional ? "you may " : "") + (Amount == 1 ? "add one mana of any color" : "add two mana in any combination of colors")
        + (Then.Count == 0 ? "" : ", then " + string.Join(", then ", Then.Select(effect => effect.Describe())));
    internal override IReadOnlyList<IEffect> FollowUp(IReadOnlyList<string> selected) =>
        Then.Count > 0 && selected is [var choice] && choice.StartsWith("mana:", StringComparison.Ordinal) ? Then : [];
    internal override DecisionKind Kind => DecisionKind.ChooseOne;
    internal override string Prompt(MatchState state, PlayerId controller) =>
        (Optional ? "You may add " : "Add ") + (Amount == 1 ? "one mana of any color." : "two mana in any combination of colors.");

    internal override PlayerId? ChooserOf(MatchState state, AbilityResolution resolution)
    {
        _land = resolution.EventController?.Object is { IsValid: true } land ? land : null;
        return resolution.EventController?.Player is { } player && player.IsValid ? player : resolution.Controller;
    }

    internal override DecisionOption[] Options(MatchState state, PlayerId controller, CardInstanceId source)
    {
        var colors = new[] { MagicColors.White, MagicColors.Blue, MagicColors.Black, MagicColors.Red, MagicColors.Green };
        var options = new List<DecisionOption>();
        if (Amount == 1)
            foreach (var color in colors)
                options.Add(new DecisionOption($"mana:{color.Letter()}", $"Add {{{color.Letter()}}}", _land ?? source));
        else
            for (var i = 0; i < colors.Length; i++)
                for (var j = i; j < colors.Length; j++)
                    options.Add(new DecisionOption($"mana:{colors[i].Letter()}{colors[j].Letter()}",
                        $"Add {{{colors[i].Letter()}}}{{{colors[j].Letter()}}}", _land ?? source));
        if (Optional) options.Add(new DecisionOption(DecisionOptions.Decline, "Do not add mana"));
        return [.. options];
    }

    internal override void Apply(MatchState state, IEffectRuntime runtime, PlayerId controller, IReadOnlyList<string> selected)
    {
        if (selected is not [var choice] || !choice.StartsWith("mana:", StringComparison.Ordinal)) return;
        foreach (var letter in choice["mana:".Length..].GroupBy(letter => letter))
        {
            var color = letter.Key switch
            {
                'W' => MagicColors.White, 'U' => MagicColors.Blue, 'B' => MagicColors.Black,
                'R' => MagicColors.Red, _ => MagicColors.Green,
            };
            MagicMana.AddProduced(state, controller, _land ?? default, color, letter.Count(), runtime);
        }
    }
}

/// <summary>"adds {G} for each Elf on the battlefield" (Elvish Guidance).</summary>
internal sealed class AddElfCountManaEffect : EffectComponent
{
    public override string Id => "elf-count-mana";
    public override string Describe() => "add {G} for each Elf on the battlefield";

    public override void Resolve(EffectContext context)
    {
        var land = context.Resolution.EventController?.Object is { IsValid: true } tapped ? tapped : default;
        var player = context.Resolution.EventController?.Player is { } eventPlayer && eventPlayer.IsValid ? eventPlayer
            : context.State.Cards.TryGet(land) is { } tappedLand ? tappedLand.Controller : context.Controller;
        var elves = context.State.Battlefields.Count(card => MagicRules.HasCurrentSubtype(context.State, card.Id, "Elf"));
        if (elves > 0) MagicMana.AddProduced(context.State, player, land, MagicColors.Green, elves, context.Runtime);
    }
}



/// <summary>
/// Caged Sun: "Whenever a land's ability causes you to add one or more mana of the chosen color, add one additional mana of that
/// color." (older wording: "Whenever a land's ability adds one or more mana of the chosen color, ..."). A triggered mana ability
/// (CR 605.1b): it triggers on a mana ability of a land, not only on tapping (CR 106.12a), doesn't use the stack and resolves
/// right after the land's mana ability (CR 605.4a). Each such permanent its controller controls adds one mana of its chosen color.
/// </summary>
internal static partial class ChosenColorLandManaBonus
{
    [GeneratedRegex(@"\AWhenever a land's ability (?:causes you to add|adds) one or more mana of the chosen color, add one additional mana of that color\.\z",
        RegexOptions.CultureInvariant)]
    private static partial Regex Line();

    internal static bool IsLine(string line) => Line().IsMatch(line.Trim());

    internal static void Apply(MatchState state, CardInstance land, PlayerId player, IReadOnlyDictionary<string, int> before, IEffectRuntime runtime)
    {
        if (!MagicRules.HasCurrentType(state, land.Id, MagicCardTypes.Land)) return;
        var added = new HashSet<MagicColors>();
        foreach (var (key, amount) in state.Player(player).Resources.Amounts)
            if (amount > before.GetValueOrDefault(key) && ProducedMana.ColorOf(key) is { } color)
                added.Add(color);
        if (added.Count == 0) return;
        foreach (var source in state.Battlefields.Where(permanent => !permanent.IsFaceDown && permanent.Controller == player
                     && MagicRules.HasPrintedAbilities(permanent)).ToArray())
        {
            var lines = state.Cards.GetDefinition(source.Id).OracleText.Split('$').Count(IsLine);
            if (lines == 0 || AsEntersColorChoice.ChosenColor(state, source.Id) is not { } chosen || !added.Contains(chosen)) continue;
            for (var i = 0; i < lines; i++)
            {
                MagicMana.AddProduced(state, player, source.Id, chosen, 1, runtime);
                runtime.Log($"{state.Cards.GetDefinition(source.Id).Name} adds one additional {{{chosen.Letter()}}}.");
            }
        }
    }
}
