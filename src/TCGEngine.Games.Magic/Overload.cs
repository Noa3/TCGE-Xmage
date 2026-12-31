// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Overload {cost} (CR 702.96): "You may cast this spell for its overload cost. If you do, change its text by replacing all
/// instances of \"target\" with \"each.\"" The overloaded cast is the choice <c>ChosenModes = ["magic.overloaded"]</c>: the
/// overload cost replaces the mana cost (MagicRules.SpellCostFor), the spell has no targets, and its single-target program runs
/// once for each permanent the printed target admits (OverloadedEffect; it does not target, so hexproof and protection from
/// targeting do not stop it). Read for a single permanent target only.
/// </summary>
internal static partial class Overload
{
    internal const string Choice = "magic.overloaded";
    internal const string AbilitySuffix = ":overload";

    [GeneratedRegex(@"\AOverload (?<cost>(?:\{(?:\d{1,2}|[WUBRG])\})+)(?:\s*(?:<i>)?\([^()]*\)(?:</i>)?)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex Line();

    // "target creature you don't control", "target nonland permanent": a single permanent target in the spell's own text.
    [GeneratedRegex(@"\btarget\b", RegexOptions.CultureInvariant)]
    private static partial Regex TargetWord();

    internal static bool IsLine(string line) => Line().IsMatch(line.Trim());

    internal static bool IsChosen(IReadOnlyList<string>? choices) => choices?.Contains(Choice, StringComparer.Ordinal) == true;

    /// <summary>Whether the printed instant or sorcery is an overload card whose own text names exactly one permanent target.</summary>
    internal static bool PrintsReadableOverload(string oracleText, IReadOnlyList<string> types)
    {
        if (!types.Contains(MagicCardTypes.Instant) && !types.Contains(MagicCardTypes.Sorcery)) return false;
        if (!oracleText.Contains("Overload ", StringComparison.Ordinal)) return false;
        var fields = oracleText.Split('$').Select(field => field.Trim()).Where(field => field.Length > 0).ToArray();
        if (fields.Count(IsLine) != 1) return false;
        var own = string.Join(" ", fields.Where(field => !IsLine(field)));
        return TargetWord().Matches(own).Count == 1 && !Regex.IsMatch(own, @"\b(?:any target|target (?:spell|player|opponent|instant|sorcery|activated|triggered)|target [a-z ]*card)\b");
    }

    internal static MagicMana.ManaCost? CostOf(CardDefinition definition)
    {
        if (!definition.HasType(MagicCardTypes.Instant) && !definition.HasType(MagicCardTypes.Sorcery)) return null;
        foreach (var field in definition.OracleText.Split('$'))
        {
            if (Line().Match(field.Trim()) is not { Success: true } match) continue;
            var generic = 0;
            var colors = new List<MagicColors>();
            foreach (Match symbol in Regex.Matches(match.Groups["cost"].Value, @"\{(\d{1,2}|[WUBRG])\}"))
            {
                var text = symbol.Groups[1].Value;
                if (char.IsDigit(text[0])) generic += int.Parse(text, CultureInfo.InvariantCulture);
                else colors.Add(text[0] switch
                {
                    'W' => MagicColors.White, 'U' => MagicColors.Blue, 'B' => MagicColors.Black, 'R' => MagicColors.Red, _ => MagicColors.Green,
                });
            }
            return new MagicMana.ManaCost(generic, colors);
        }
        return null;
    }

    private static bool IsPermanentSpec(ITargetSpec spec) => spec is EntryPermanentTargetSpec { UpToOne: false } or TargetSpec { Count: 1 }
        or DamageTargetSpec { CreaturesOnly: true };

    /// <summary>The overloaded program of <paramref name="spell"/>, or null when this card has none.</summary>
    internal static ActivatedAbility? Program(CardDefinition definition, ICardAbility? spell) =>
        CostOf(definition) is { } cost && PrintsReadableOverload(definition.OracleText, definition.Types)
        && spell is ActivatedAbility { Targets: [var spec], Effects.Count: > 0 } program && IsPermanentSpec(spec)
        && program.Effects.All(effect => effect is EffectComponent and not (ResolutionChoiceEffect or OptionalTriggerEffect or OptionalPaymentEffect))
            ? new ActivatedAbility(definition.Id + AbilitySuffix, "Overload " + definition.Name, [new MagicManaCost(cost)], [],
                [new OverloadedEffect(spec, program.Effects)], definition.OracleText)
            : null;
}

/// <summary>The single-target program, once for each permanent the printed target admits as the spell resolves.</summary>
internal sealed class OverloadedEffect(ITargetSpec spec, IReadOnlyList<IEffect> inner) : EffectComponent
{
    internal ITargetSpec Spec { get; } = spec;
    internal IReadOnlyList<IEffect> Inner { get; } = inner;
    public override string Id => "overloaded:" + Spec.Describe() + ":" + string.Join("+", Inner.Select(effect => effect.Id));
    public override string Describe() => string.Join(" and ", Inner.Select(effect => effect.Describe())) + " (each " + Spec.Describe().Replace("target ", "", StringComparison.Ordinal) + ")";

    public override void Resolve(EffectContext context)
    {
        var resolution = context.Resolution;
        // Every affected object is determined first (CR 608.2c), then the instructions run for each.
        foreach (var id in Spec.GetLegalTargets(context.State, context.Controller).ToArray())
        {
            if (context.State.Cards.TryGet(id) is not { Zone.Kind: ZoneKind.Battlefield }) continue;
            var one = new AbilityResolution(resolution.Id, resolution.Ability, resolution.Source, resolution.Controller, [id],
                resolution.ChosenModes, resolution.StackTargets, resolution.PlayerTargets)
            {
                TriggerObject = resolution.TriggerObject, EventController = resolution.EventController,
            };
            var each = new EffectContext(context.State, context.Controller, one, context.Runtime);
            foreach (var effect in Inner) EffectExecutor.Execute(effect, each);
            foreach (var line in one.Log) context.Log(line);
        }
    }
}

public sealed partial class MagicRules
{
    private IEnumerable<LegalAction> GetOverloadActions(MatchState state, PlayerId player)
    {
        foreach (var id in state.Zone(ZoneId.Of(ZoneKind.Hand, player)).Order.ToArray())
        {
            var definition = state.Cards.GetDefinition(id);
            if (Overload.CostOf(definition) is null || Overload.Program(definition, _pool.AsSpellAbility(definition)) is null) continue;
            var cast = new PlayCardAction { Player = player, Card = id, ChosenModes = [Overload.Choice] };
            if (Validate(state, cast).Accepted) yield return new LegalAction(cast, $"Play {definition.Name} (overloaded)", definition.Name);
        }
    }
}
