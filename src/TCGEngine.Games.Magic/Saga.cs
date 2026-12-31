// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Sagas (CR 714). Each "I, II — effect" line is a chapter ability: TriggerType.OnChapter, collected when the lore count
/// on the Saga goes from below a chapter number to at least it (CR 714.2b). A Saga enters with a lore counter (CR 714.3a) and
/// gets another as its controller's precombat main phase begins (CR 714.3b); once its lore count reaches the final chapter
/// and none of its chapter abilities is waiting or on the stack, it is sacrificed (CR 714.4). The lore count last seen is a
/// card tag, so a restored or replayed match fires each chapter exactly once.
/// </summary>
internal static partial class Saga
{
    internal const string Lore = SagaLore.CounterType;
    private const string SeenPrefix = "magic.lore-seen:";

    [GeneratedRegex(@"\A(?<chapters>[IVX]+(?:, ?[IVX]+)*)\s*(?:—|--|-|&mdash;)\s*(?<body>\S.*)\z", RegexOptions.CultureInvariant)]
    private static partial Regex ChapterLine();

    internal static bool IsSaga(IReadOnlyList<string> types) => types.Any(type => type.Contains("Saga", StringComparison.OrdinalIgnoreCase));

    internal static bool IsSaga(CardDefinition definition) => IsSaga(definition.Types);

    private static int Roman(string numeral) => numeral switch
    {
        "I" => 1, "II" => 2, "III" => 3, "IV" => 4, "V" => 5, "VI" => 6, "VII" => 7, _ => 0,
    };

    /// <summary>The chapter numbers and body of a chapter line, or null.</summary>
    internal static (int[] Chapters, string Body)? Chapter(string line)
    {
        var match = ChapterLine().Match(line.Trim());
        if (!match.Success) return null;
        var chapters = match.Groups["chapters"].Value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(Roman).ToArray();
        return chapters.Length == 0 || chapters.Any(chapter => chapter == 0) ? null : (chapters, match.Groups["body"].Value);
    }

    /// <summary>The final chapter number (CR 714.2d), or 0 when the card has no chapter line.</summary>
    internal static int FinalChapter(CardDefinition definition) =>
        definition.OracleText.Split('$').Select(field => Chapter(field)?.Chapters.Max() ?? 0).DefaultIfEmpty(0).Max();

    /// <summary>The reminder line "(As this Saga enters and after your draw step, add a lore counter. ...)".</summary>
    internal static bool IsReminder(string line)
    {
        var text = line.Trim().Replace("<i>", string.Empty, StringComparison.Ordinal).Replace("</i>", string.Empty, StringComparison.Ordinal);
        return text.StartsWith("(As this Saga enters", StringComparison.Ordinal) && text.EndsWith(')');
    }

    internal static TriggeredAbility? Read(XmageCard card, string text, string id, Func<string, IReadOnlyList<IEffect>?> body)
    {
        if (!IsSaga(card.Types) || Chapter(text) is not { } chapter
            || (body(Lowered(chapter.Body)) ?? body(chapter.Body) ?? SpellBody(chapter.Body)) is not { } effects) return null;
        return new TriggeredAbility(id, "Chapter " + string.Join(", ", chapter.Chapters), TriggerType.OnChapter, [], [], effects, text,
            [new LoreCounterAsItselfCondition()], needsOnBattlefield: true, step: "");
    }

    internal static bool Supports(CardDefinition definition, TriggeredAbility ability) =>
        ability is { Trigger: TriggerType.OnChapter, Costs.Count: 0, NeedsOnBattlefield: true, Step.Length: 0,
            Conditions: [LoreCounterAsItselfCondition] }
        && IsSaga(definition) && Chapter(ability.Text) is { } chapter
        && (ability.Targets.Count == 0 && (ExactTriggerBody.Matches(Lowered(chapter.Body), definition.Name, ability.Effects)
                || ExactTriggerBody.Matches(chapter.Body, definition.Name, ability.Effects)
                || SpellBody(chapter.Body) is { } spell && spell.Select(effect => effect.Id).SequenceEqual(ability.Effects.Select(effect => effect.Id)))
                && !ExactTriggerBody.HasUnanswerableScry(ability.Effects)
            || ability.Targets.Count > 0 && TargetedTriggerBody.Supports(definition, ability));

    // A chapter is a sentence; the shared trigger-body readers read the clause after "When ~ enters, ", which starts lowercase.
    private static string Lowered(string body) =>
        body.Length > 1 && char.IsUpper(body[0]) && char.IsLower(body[1]) ? char.ToLowerInvariant(body[0]) + body[1..] : body;

    // An untargeted chapter read as a spell's instructions (the same reader a sorcery with this text uses).
    private static IReadOnlyList<IEffect>? SpellBody(string body) =>
        SpellInterpreter.ReadBody(body) is { Targets.Count: 0, Effects.Count: > 0 } spell && !ExactTriggerBody.HasUnanswerableScry(spell.Effects)
            ? spell.Effects : null;

    internal static bool HasChapter(TriggeredAbility ability, int chapter) =>
        Chapter(ability.Text) is { } read && read.Chapters.Contains(chapter);

    internal static int Seen(CardInstance card) =>
        card.Tags.FirstOrDefault(tag => tag.StartsWith(SeenPrefix, StringComparison.Ordinal)) is { } tag
            && int.TryParse(tag.AsSpan(SeenPrefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var seen) ? seen : 0;

    internal static void SetSeen(CardInstance card, int seen)
    {
        card.Tags.RemoveWhere(tag => tag.StartsWith(SeenPrefix, StringComparison.Ordinal));
        if (seen > 0) card.Tags.Add(SeenPrefix + seen.ToString(CultureInfo.InvariantCulture));
    }
}

/// <summary>The Saga that got lore counters is this ability's source.</summary>
public sealed class LoreCounterAsItselfCondition : IEventAwareCondition
{
    public bool IsMetFor(EffectContext context, IReadOnlyList<CardInstanceId> subjects) => subjects.Contains(context.Resolution.Source);
    public bool IsMet(EffectContext context) => false;
    public string Describe() => "lore counters were put on this Saga";
}

public sealed partial class MagicRules
{
    private bool IsLiveSaga(MatchState state, CardInstance card) =>
        !card.IsFaceDown && card.Zone.Kind == ZoneKind.Battlefield && Saga.IsSaga(state.Cards.GetDefinition(card.Id))
        && HasPrintedAbilities(card);

    // CR 714.3b: as the precombat main phase begins, the active player puts a lore counter on each Saga they control.
    private void AddPrecombatLore(MatchState state, IEffectRuntime runtime, string phase)
    {
        if (phase != nameof(MagicPhase.PrecombatMain)) return;
        foreach (var saga in state.Battlefields.Where(card => state.IsActivePlayer(card.Controller) && IsLiveSaga(state, card)).ToArray())
            runtime.AddCounter(saga.Id, Saga.Lore, 1);
        CollectChapterTriggers(state, runtime);
    }

    // CR 714.2b: a chapter ability triggers when the lore count goes from below its number to at least it.
    private void CollectChapterTriggers(MatchState state, IEffectRuntime runtime)
    {
        foreach (var saga in state.Battlefields.Where(card => IsLiveSaga(state, card)).ToArray())
        {
            var now = saga.CounterTotal(Saga.Lore);
            var seen = Saga.Seen(saga);
            if (now == seen) continue;
            Saga.SetSeen(saga, now);
            for (var chapter = seen + 1; chapter <= now; chapter++)
                foreach (var pending in _triggers.Collect(state, runtime, TriggerType.OnChapter, $"Chapter {chapter}.", [saga.Id], Saga.Supports)
                             .Where(pending => pending.Source == saga.Id && Saga.HasChapter(pending.Ability, chapter)))
                {
                    _waitingTriggers.Add(pending);
                    runtime.Log($"{pending.Controller} has a waiting trigger: {pending.Ability.Name}");
                }
        }
    }

    // CR 714.4: a Saga whose lore count reached its final chapter, with no chapter ability waiting or on the stack, is sacrificed.
    // The check only names them: they leave together with the round's other permanents (CR 704.3), which it was taken before.
    private CardInstance[] CaptureFinishedSagas(MatchState state, IEffectRuntime runtime)
    {
        CollectChapterTriggers(state, runtime);
        CollectMonstrousTriggers(state, runtime);
        CollectSuspendCast(state, runtime);
        return state.Battlefields.Where(card => IsLiveSaga(state, card)
                && Saga.FinalChapter(state.Cards.GetDefinition(card.Id)) is > 0 and var final && card.CounterTotal(Saga.Lore) >= final
                && !_waitingTriggers.Any(pending => pending.Source == card.Id && pending.Ability.Trigger == TriggerType.OnChapter)
                && !state.Stack.Any(entry => entry.Kind == StackItemKind.TriggeredAbility && entry.SourceCard == card.Id))
            .ToArray();
    }

    private static void SacrificeFinishedSagas(MatchState state, IEffectRuntime runtime, CardInstance[] finished, List<string> applied)
    {
        // An animated Saga may have been destroyed in the same round.
        var done = finished.Where(card => card.Zone.Kind == ZoneKind.Battlefield).Select(card => card.Id).ToArray();
        if (done.Length == 0) return;
        Sacrifices.Together(runtime, done);
        foreach (var id in done) applied.Add($"{state.Cards.GetDefinition(id).Name} was sacrificed (final chapter).");
    }
}
