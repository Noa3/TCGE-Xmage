// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

public static partial class OracleInterpreter
{
    // Joins a printed mode list onto its head line so the whole modal trigger is read as one ability.
    internal const string ModeSeparator = " \u2022 ";

    // "choose one that hasn't been chosen" (CR 700.2): each mode can be chosen once for the object.
    private const string Unchosen = " that hasn't been chosen";
    private static string ChooseWords(Match match) => ", choose one" + (match.Groups["unchosen"].Success ? Unchosen : "") + " \u2014 ";

    // \uFFFD: rows whose em dash or bullet was lost to a broken encoding.
    [GeneratedRegex(@"\A(?<head>(?:When|Whenever|At) .+?),? choose one(?<unchosen> that hasn['\u2019]t been chosen)? ?(?:\u2014|--|-|&mdash;?|\uFFFD)\s*\z", RegexOptions.CultureInvariant)]
    private static partial Regex ModalTriggerHeadLine();

    [GeneratedRegex(@"\A(?<head>(?:When|Whenever|At) .+?), choose one(?<unchosen> that hasn't been chosen)? \u2014 (?<modes>.+)\z", RegexOptions.CultureInvariant)]
    private static partial Regex MergedModalTrigger();

    /// <summary>
    /// The card's text fields, with a permanent's "&lt;trigger&gt;, choose one —" head and its bulleted modes merged into one
    /// field ("&lt;trigger&gt;, choose one — A • B"). Other fields are returned unchanged.
    /// </summary>
    internal static IEnumerable<string> MergeModalTriggerFields(XmageCard card, string text)
    {
        var parts = text.Split('$');
        if (!MagicCardTypes.IsPermanent(card.Types)) return parts;
        var merged = new List<string>();
        for (var i = 0; i < parts.Length; i++)
        {
            var line = AbilityWordless(parts[i].Trim());
            if (InlineModalTrigger().Match(line) is { Success: true } inline)
            {
                var inlineModes = inline.Groups["modes"].Value.Split("; or ", StringSplitOptions.TrimEntries)
                    .Select(mode => mode.Length == 0 ? mode : char.ToUpperInvariant(mode[0]) + mode[1..])
                    .Select(mode => mode.EndsWith('.') ? mode : mode + ".").ToArray();
                merged.Add(inlineModes.Length is >= 2 and <= 5 && inlineModes.All(mode => mode.Length > 1)
                    ? inline.Groups["head"].Value + ChooseWords(inline) + string.Join(ModeSeparator, inlineModes) : parts[i]);
                continue;
            }
            if (ModalTriggerHeadLine().Match(line) is not { Success: true } head) { merged.Add(parts[i]); continue; }
            var modes = new List<string>();
            var j = i + 1;
            while (j < parts.Length && parts[j].Trim() is { Length: > 0 } mode && (mode[0] is '\u2022' or '*' or '\uFFFD'))
            {
                modes.Add(mode.TrimStart('\u2022', '*', '\uFFFD', ' ').Trim());
                j++;
            }
            // Older rows print the modes without bullets as the card's last fields.
            if (modes.Count == 0 && parts.Length - i - 1 is >= 2 and <= 5)
            {
                modes.AddRange(parts[(i + 1)..].Select(mode => mode.Trim()));
                j = parts.Length;
                if (modes.Any(mode => mode.Length == 0)) modes.Clear();
            }
            if (modes.Count is < 2 or > 5) { merged.Add(parts[i]); continue; }
            merged.Add(head.Groups["head"].Value + ChooseWords(head) + string.Join(ModeSeparator, modes));
            i = j - 1;
        }
        return merged;
    }

    // "Landfall — " and other ability words name the trigger without changing it (CR 207.2c).
    private static string AbilityWordless(string line) =>
        Regex.Replace(line, @"\A(?:<i>)?[A-Z][A-Za-z' ]{2,30}(?:</i>)?\s*(?:\u2014|--|-|\uFFFD)\s*(?=(?:When|Whenever|At) )", string.Empty,
            RegexOptions.CultureInvariant);

    // Older rows print "<trigger>, choose one - A; or B." in one field.
    [GeneratedRegex(@"\A(?<head>(?:When|Whenever|At) .+?),? choose one(?<unchosen> that hasn['\u2019]t been chosen)? ?(?:\u2014|--|-|&mdash;?|\uFFFD) (?<modes>.+?; or .+)\z", RegexOptions.CultureInvariant)]
    private static partial Regex InlineModalTrigger();

    /// <summary>
    /// A modal trigger. Each mode is either untargeted trigger instructions (ExactTriggerBody) or a single-target body
    /// (TargetedTriggerBody); the mode and its target are chosen together as the ability is put on the stack (CR 700.2a,
    /// 603.3c), and only that mode's program is stacked (<see cref="ModalTriggerModeAbility"/>).
    /// </summary>
    internal static TriggeredAbility? ReadModalTrigger(XmageCard card, string line, int index)
    {
        if (MergedModalTrigger().Match(line) is not { Success: true } match) return null;
        var head = match.Groups["head"].Value;
        var labels = match.Groups["modes"].Value.Split(ModeSeparator, StringSplitOptions.TrimEntries);
        var synthetic = head + ", draw a card.";
        if ((ExactCompoundBody(card, ReadTrigger(card, synthetic, index)) ?? ExactTriggerFallback.Read(card, synthetic, index))
            is not TriggeredAbility { Targets.Count: 0, Effects: [DrawCardsEffect { Count: 1 }] } shape) return null;
        if (ModalTriggerModesEffect.ReadModes(labels, card.Name) is not { } modes) return null;
        return new TriggeredAbility(shape.Id, shape.Name, shape.Trigger, shape.Costs, [], [new ModalTriggerModesEffect(labels, modes, match.Groups["unchosen"].Success)],
            line, shape.Conditions, shape.NeedsOnBattlefield, shape.Step);
    }

    /// <summary>The supports predicate of a head family, extended to modal triggers whose head belongs to it.</summary>
    internal static bool ModalAware(Func<CardDefinition, TriggeredAbility, bool> supports, CardDefinition definition, TriggeredAbility ability) =>
        supports(definition, ability)
        || ModalTriggerShape(ability) is { } shape && supports(definition, shape) && SupportsModalTrigger(definition, ability)
        // A die-roll trigger is collected wherever its head would be, like a modal one (MagicDieRolls).
        || DieRollTriggerShape(ability) is { } die && supports(definition, die) && SupportsDieRollTrigger(definition, ability);

    internal static bool IsModalTrigger(ICardAbility ability) => ability is TriggeredAbility { Effects: [ModalTriggerModesEffect] };

    private const string ModeTextMarker = " #mode:";

    /// <summary>The stacked program of one mode: the modal trigger's head with that mode's target and instructions.</summary>
    internal static TriggeredAbility ModalTriggerModeAbility(TriggeredAbility modal, int index)
    {
        var mode = ((ModalTriggerModesEffect)modal.Effects[0]).Modes[index];
        return new TriggeredAbility($"{modal.Id}:mode:{index}", modal.Name, modal.Trigger, modal.Costs,
            mode.Spec is null ? [] : [mode.Spec], mode.Effects, modal.Text + ModeTextMarker + index,
            modal.Conditions, modal.NeedsOnBattlefield, modal.Step);
    }

    /// <summary>The modal trigger and mode index a stacked mode program came from, by its saved id and text.</summary>
    internal static (string BaseId, string BaseText, int Index)? ParseModalTriggerMode(string id, string text)
    {
        var split = id.LastIndexOf(":mode:", StringComparison.Ordinal);
        var marker = text.LastIndexOf(ModeTextMarker, StringComparison.Ordinal);
        return split > 0 && marker > 0
            && int.TryParse(id[(split + ":mode:".Length)..], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var index)
            && text[(marker + ModeTextMarker.Length)..] == index.ToString(System.Globalization.CultureInfo.InvariantCulture)
            ? (id[..split], text[..marker], index) : null;
    }

    internal static bool IsModalTriggerMode(ICardAbility ability) =>
        ability is TriggeredAbility && ParseModalTriggerMode(ability.Id, ability.Text) is not null;

    /// <summary>The synthetic single-instruction twin a modal trigger is admitted through, or null.</summary>
    internal static TriggeredAbility? ModalTriggerShape(TriggeredAbility ability)
    {
        if (!IsModalTrigger(ability) || MergedModalTrigger().Match(ability.Text) is not { Success: true } match) return null;
        return new TriggeredAbility(ability.Id, ability.Name, ability.Trigger, ability.Costs, [], [new DrawCardsEffect(1)],
            match.Groups["head"].Value + ", draw a card.", ability.Conditions, ability.NeedsOnBattlefield, ability.Step);
    }

    internal static bool SupportsModalTrigger(CardDefinition definition, TriggeredAbility ability) =>
        ability is { Targets.Count: 0, Effects: [ModalTriggerModesEffect choice] }
        && MergedModalTrigger().Match(ability.Text) is { Success: true } match
        && match.Groups["modes"].Value.Split(ModeSeparator, StringSplitOptions.TrimEntries) is var labels
        && labels.SequenceEqual(choice.Labels) && choice.Unchosen == match.Groups["unchosen"].Success
        && ModalTriggerModesEffect.ReadModes(labels, definition.Name) is { } modes
        && modes.Count == choice.Modes.Count && modes.Zip(choice.Modes).All(pair => pair.First.SameAs(pair.Second))
        && definition.OracleText.Contains(choice.Labels[0][1..].TrimEnd('.'), StringComparison.Ordinal)
        && ModalTriggerShape(ability) is { } shape && MagicRules.SupportsAutomaticTrigger(definition, shape);

    /// <summary>A stacked mode program is exactly the mode of a supported modal trigger the definition prints.</summary>
    internal static bool SupportsModalTriggerMode(CardDefinition definition, TriggeredAbility ability)
    {
        if (ParseModalTriggerMode(ability.Id, ability.Text) is not var (baseId, baseText, index)) return false;
        var card = new XmageCard { Name = definition.Name, Types = definition.Types, OracleText = definition.OracleText };
        if (ReadModalTrigger(card, baseText, 0) is not { } again) return false;
        var modal = new TriggeredAbility(baseId, ability.Name, ability.Trigger, ability.Costs, [], again.Effects, baseText,
            ability.Conditions, ability.NeedsOnBattlefield, ability.Step);
        if (!SupportsModalTrigger(definition, modal) || again.Trigger != ability.Trigger || again.Step != ability.Step
            || again.Conditions.Count != ability.Conditions.Count
            || !again.Conditions.Zip(ability.Conditions).All(pair => pair.First.GetType() == pair.Second.GetType())
            || index >= ((ModalTriggerModesEffect)again.Effects[0]).Modes.Count) return false;
        var expected = ModalTriggerModeAbility(modal, index);
        return expected.Targets.Select(target => target.Describe()).SequenceEqual(ability.Targets.Select(target => target.Describe()))
            && expected.Effects.Select(effect => effect.Id).SequenceEqual(ability.Effects.Select(effect => effect.Id));
    }
}

/// <summary>One printed mode of a modal trigger: an optional single target and the instructions.</summary>
internal sealed record ModalTriggerMode(string Label, ITargetSpec? Spec, IReadOnlyList<IEffect> Effects)
{
    internal bool SameAs(ModalTriggerMode other) => Label == other.Label
        && (Spec?.Describe() ?? "") == (other.Spec?.Describe() ?? "")
        && Effects.Select(effect => effect.Id).SequenceEqual(other.Effects.Select(effect => effect.Id));
}

/// <summary>
/// "&lt;trigger&gt;, choose one — A • B" (CR 700.2): the registered program of a modal trigger. It is never resolved;
/// placement asks for the mode (and its target) and stacks that mode's own program instead.
/// </summary>
internal sealed class ModalTriggerModesEffect(IReadOnlyList<string> labels, IReadOnlyList<ModalTriggerMode> modes, bool unchosen = false) : EffectComponent
{
    internal IReadOnlyList<string> Labels { get; } = labels;
    internal IReadOnlyList<ModalTriggerMode> Modes { get; } = modes;
    /// <summary>"choose one that hasn't been chosen": a mode chosen once for this object is not offered again.</summary>
    internal bool Unchosen { get; } = unchosen;
    public override string Id => "modal-trigger:" + (Unchosen ? "unchosen:" : "") + string.Join("|", Modes.Select(mode =>
        (mode.Spec is null ? "" : mode.Spec.Describe() + ">") + string.Join("+", mode.Effects.Select(effect => effect.Id))));
    public override string Describe() => "choose one" + (Unchosen ? " that hasn't been chosen" : "") + " \u2014 " + string.Join("; or ", Labels);
    public override void Resolve(EffectContext context) =>
        throw new InvalidOperationException("A modal trigger is stacked as its chosen mode.");

    /// <summary>Every mode as complete trigger instructions with at most one target, or null.</summary>
    internal static IReadOnlyList<ModalTriggerMode>? ReadModes(IReadOnlyList<string> labels, string cardName)
    {
        var modes = new List<ModalTriggerMode>();
        foreach (var label in labels)
        {
            if (label.Length < 2) return null;
            // A mode that starts with the card's name keeps it as printed.
            var body = label.StartsWith(cardName, StringComparison.Ordinal) ? label : char.ToLowerInvariant(label[0]) + label[1..];
            if (label.Contains("target", StringComparison.OrdinalIgnoreCase))
            {
                if (TargetedTriggerBody.Read(body, cardName, allowSpellBody: false, another: true) is not { } targeted
                    || targeted.Effects.Any(effect => effect is TargetedBody or ResolutionChoiceEffect or OptionalPaymentEffect)) return null;
                modes.Add(new ModalTriggerMode(label, targeted.Spec, targeted.Effects));
                continue;
            }
            if (ExactTriggerBody.Read(body, cardName) is not { Count: > 0 } effects
                || ExactTriggerBody.HasUnanswerableScry(effects)
                || effects.Any(effect => effect is TargetedBody)) return null;
            modes.Add(new ModalTriggerMode(label, null, effects));
        }
        return modes;
    }
}
