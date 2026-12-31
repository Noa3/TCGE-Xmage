// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Exert (CR 701.43): "You may exert ~ as it attacks. When you do, &lt;instructions&gt;."
/// <list type="bullet">
/// <item>The choice is made as attackers are declared (CR 701.43a, 508.1): the declaring player lists the exerted
/// attackers on <see cref="DeclareAttackersAction.Exerted"/>, beside the plain declarations the seat is offered.</item>
/// <item>An exerted permanent doesn't untap during its exerting player's next untap step (CR 701.43a); exerting it
/// again before that step changes nothing (CR 701.43b). That is <see cref="NextUntapRestriction"/>, whose step is fixed
/// to the player and survives a change of control.</item>
/// <item>"When you do" is a reflexive trigger (CR 603.12) that triggers as the creature is exerted, which is the moment
/// the creature is declared as an attacker: the instructions are read as the self-attack trigger "Whenever ~ attacks,
/// &lt;instructions&gt;" with one more condition, that this declaration exerted the creature. Both wait for the same
/// priority (CR 603.3), so the two are the same ability in play.</item>
/// <item>"Whenever you exert a creature" is the keyword action reported to <see cref="PlayerActionTriggers"/>, once per
/// exerted creature.</item>
/// </list>
/// </summary>
internal static partial class Exert
{
    /// <summary>The exerted-in-this-declaration mark: turn-stamped, cleared at the creature's next declaration.</summary>
    internal const string Kind = "magic.exerted";

    /// <summary>The keyword action name for "Whenever you exert a creature" (PlayerActionTriggers).</summary>
    internal const string Action = "exert";

    [GeneratedRegex(@"\AYou may exert (?<subject>.+?) as it attacks\.(?: When you do, (?<body>.+))?\z", RegexOptions.CultureInvariant)]
    private static partial Regex Line();

    [GeneratedRegex(@"\s*\((?:An exerted creature|It) won't untap during your next untap step\.\)\s*\z", RegexOptions.CultureInvariant)]
    private static partial Regex Reminder();

    private static string Clean(string line) => Reminder().Replace(line.Trim(), string.Empty).Trim();

    private static bool IsSubject(string subject, string name) =>
        subject == name || subject == "this creature" || name.Contains(',') && subject == name[..name.IndexOf(',')];

    /// <summary>Whether the line is this card's exert permission (with or without a "When you do" part).</summary>
    internal static bool IsLine(string line, string name) =>
        Line().Match(Clean(line)) is { Success: true } match && IsSubject(match.Groups["subject"].Value, name);

    /// <summary>The "When you do" instructions of the card's exert line, or null when the line has none or is another line.</summary>
    internal static string? Body(string line, string name) =>
        Line().Match(Clean(line)) is { Success: true } match && IsSubject(match.Groups["subject"].Value, name)
            && match.Groups["body"].Success ? match.Groups["body"].Value : null;

    /// <summary>The self-attack sentence the "When you do" instructions are read as.</summary>
    internal static string AttackSentence(string name, string body) => $"Whenever {name} attacks, {body}";

    /// <summary>Whether the permanent may be exerted as it attacks: its printed text carries the exert line.</summary>
    internal static bool Has(CardDefinition definition) =>
        definition.OracleText.Split('$').Any(field => IsLine(field, definition.Name));

    /// <summary>Whether an activation cost of the permanent exerts it ("{T}, Exert ~: ...").</summary>
    internal static bool HasCost(CardDefinition definition) =>
        definition.OracleText.Split('$').Any(field => field.Contains($"Exert {definition.Name}:", StringComparison.Ordinal)
            || field.Contains($"Exert {definition.Name},", StringComparison.Ordinal)
            || definition.Name.Contains(',') && field.Contains($"Exert {definition.Name[..definition.Name.IndexOf(',')]}", StringComparison.Ordinal)
            || field.Contains("Exert this creature", StringComparison.Ordinal));

    internal static bool Has(MatchState state, CardInstanceId id) =>
        state.Cards.TryGet(id) is { IsFaceDown: false } && Has(state.Cards.GetDefinition(id));

    /// <summary>Whether this declaration exerted the creature (the mark of its latest declaration).</summary>
    internal static bool ExertedAsItAttacked(MatchState state, CardInstanceId id) =>
        state.Cards.TryGet(id) is { } card && card.TurnBound.Any(effect => effect.Kind == Kind && effect.ExpiresOnTurn == state.TurnNumber);

    /// <summary>Validates the declaration's exerted attackers, or null when they are legal.</summary>
    internal static string? Error(MatchState state, DeclareAttackersAction attack)
    {
        if (attack.Exerted is not { Count: > 0 } exerted) return null;
        var seen = new HashSet<CardInstanceId>();
        foreach (var id in exerted)
        {
            if (!seen.Add(id)) return "A creature can only be exerted once in a declaration.";
            if (!attack.Attackers.Contains(id)) return "Only a declaring attacker can be exerted as it attacks.";
            if (!Has(state, id)) return $"{state.Cards.GetDefinition(id).Name} cannot be exerted as it attacks.";
        }
        return null;
    }

    /// <summary>Exerts the declaration's chosen attackers (CR 701.43a) and returns them; clears the mark of every other
    /// declared attacker so that a later combat's declaration does not see an earlier exertion.</summary>
    internal static IReadOnlyList<CardInstanceId> Apply(MatchState state, IEffectRuntime runtime, DeclareAttackersAction attack)
    {
        foreach (var id in attack.Attackers)
            state.Cards.TryGet(id)?.TurnBound.RemoveAll(effect => effect.Kind == Kind);
        if (attack.Exerted is not { Count: > 0 } exerted) return [];
        foreach (var id in exerted)
        {
            if (state.Cards.TryGet(id) is not { Zone.Kind: ZoneKind.Battlefield } card) continue;
            NextUntapRestriction.Apply(card, attack.Player);
            card.TurnBound.Add(new TurnBoundEffect(Kind, null, state.TurnNumber));
            runtime.Log($"{attack.Player} exerts {state.Cards.GetDefinition(id).Name}.");
        }
        return exerted;
    }

    /// <summary>
    /// The trigger read from an exert line: the self-attack trigger of its instructions, printed text and the exerted
    /// condition added. Null when that sentence does not read as a self-attack trigger.
    /// </summary>
    internal static TriggeredAbility? Wrap(object? read, string line)
    {
        if (read is not TriggeredAbility { Trigger: TriggerType.OnAttacks } attack
            || attack.Conditions.Any(condition => condition is ExertedSelfCondition)) return null;
        return new TriggeredAbility(attack.Id, attack.Name, attack.Trigger, attack.Costs, attack.Targets, attack.Effects,
            line.Trim(), [.. attack.Conditions, new ExertedSelfCondition()], attack.NeedsOnBattlefield, attack.Step);
    }

    /// <summary>
    /// For the support gates: an exert trigger is judged as the self-attack trigger it was read as, on the definition with
    /// that sentence in place of the exert line. Null when the ability is not an exert trigger of this definition.
    /// </summary>
    internal static (CardDefinition Definition, TriggeredAbility Ability)? Unwrap(CardDefinition definition, TriggeredAbility ability)
    {
        if (!ability.Conditions.Any(condition => condition is ExertedSelfCondition)) return null;
        if (Body(ability.Text, definition.Name) is not { } body) return null;
        var fields = definition.OracleText.Split('$');
        var at = Array.FindIndex(fields, field => field.Trim() == ability.Text);
        if (at < 0) return null;
        var sentence = AttackSentence(definition.Name, body);
        fields[at] = sentence;
        var text = string.Join('$', fields);
        var plain = new TriggeredAbility(ability.Id, ability.Name, ability.Trigger, ability.Costs, ability.Targets, ability.Effects,
            sentence, ability.Conditions.Where(condition => condition is not ExertedSelfCondition).ToArray(),
            ability.NeedsOnBattlefield, ability.Step);
        return (new CardDefinition
        {
            Id = definition.Id, Name = definition.Name, OracleText = text, RulesText = text, Types = definition.Types,
            Keywords = definition.Keywords, Tags = definition.Tags, Stats = definition.Stats, Costs = definition.Costs,
            Abilities = definition.Abilities, ManaValue = definition.ManaValue, ManaColors = definition.ManaColors,
            PrintedManaCost = definition.PrintedManaCost, SetCode = definition.SetCode, CollectorNumber = definition.CollectorNumber,
            Rarity = definition.Rarity, RulesVersion = definition.RulesVersion, LocalizedNames = definition.LocalizedNames,
            Extra = definition.Extra,
        }, plain);
    }
}

/// <summary>"Exert ~" in an activation cost (CR 701.43): paid in MagicCardPool.PayAbilityCosts, reported as the keyword action.</summary>
internal sealed record ExertSourceCost : ICost
{
    public string ResourceType => string.Empty;
    public int Amount => 0;
    public string Describe() => "exert this permanent";
}

/// <summary>"When you do": the trigger's own source was exerted as this declaration made it an attacker.</summary>
internal sealed class ExertedSelfCondition : IEventAwareCondition
{
    public bool IsMet(EffectContext context) => Exert.ExertedAsItAttacked(context.State, context.Resolution.Source);
    public string Describe() => "you exerted it as it attacked";
    public bool IsMetFor(EffectContext context, IReadOnlyList<CardInstanceId> attackers) =>
        attackers.Contains(context.Resolution.Source) && Exert.ExertedAsItAttacked(context.State, context.Resolution.Source);
}
