// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "As ~ enters, choose a color [other than &lt;color&gt;]." (CR 614.12) and the combined land sentence "This land enters
/// tapped. As it enters, choose a color [other than &lt;color&gt;]." The choice is a fact of the permanent: a TurnBound entry
/// "magic.chosen-color" whose keyword is the color, kept in snapshots and read by <see cref="AddChosenColorManaEffect"/>.
/// </summary>
/// <remarks>
/// Same timing as <see cref="AsEntersLifePayment"/>: the permanent enters and its controller answers before anything else
/// can happen, so no ability of it can be used while the color is unknown.
/// </remarks>
internal static partial class AsEntersColorChoice
{
    internal const string Prefix = "magic.as-enters-color:";
    internal const string Marker = "magic.chosen-color";

    [GeneratedRegex(@"\A(?:(?<tapped>(?:This land|(?<who>.+?)) enters (?:the battlefield )?tapped\.) As it enters|As (?<who>.+?) enters(?: the battlefield)?), choose a color(?: other than (?<except>white|blue|black|red|green))?\.\z",
        RegexOptions.CultureInvariant)]
    private static partial Regex Clause();

    internal sealed record Choice(bool EntersTapped, MagicColors? Except);

    internal static Choice? Read(string name, IReadOnlyList<string> types, string line)
    {
        if (Clause().Match(line.Trim()) is not { Success: true } match) return null;
        var tapped = match.Groups["tapped"].Success;
        var who = match.Groups["who"].Value;
        if (tapped
            ? !types.Contains(MagicCardTypes.Land, StringComparer.OrdinalIgnoreCase)
                || who.Length > 0 && who != name && who != "This land"
            : who != name
              && !(who == "this land" && types.Contains(MagicCardTypes.Land, StringComparer.OrdinalIgnoreCase)))
            return null;
        MagicColors? except = match.Groups["except"].Success
            ? AddAnyManaEffect.AllColours.First(color => color.ToString().Equals(match.Groups["except"].Value, StringComparison.OrdinalIgnoreCase))
            : null;
        return new Choice(tapped, except);
    }

    internal static Choice? Of(string name, IReadOnlyList<string> types, string oracleText) =>
        oracleText.Split('$').Select(line => Read(name, types, line)).FirstOrDefault(choice => choice is not null);

    internal static Choice? Of(CardDefinition definition) => Of(definition.Name, definition.Types, definition.OracleText);

    /// <summary>The color chosen for this permanent as it entered, if any.</summary>
    internal static MagicColors? ChosenColor(MatchState state, CardInstanceId id) =>
        state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield } card
        && card.TurnBound.FirstOrDefault(effect => effect.Kind == Marker).Keyword is { } keyword
        && Enum.TryParse<MagicColors>(keyword, out var color) && AddAnyManaEffect.AllColours.Contains(color)
            ? color : null;

    internal static bool IsQuestion(DecisionRequest request) => request.AbilityId?.StartsWith(Prefix, StringComparison.Ordinal) == true;

    private static string KeyFor(CardInstanceId card) => Prefix + card.Value.ToString(CultureInfo.InvariantCulture);

    private static string Prompt(string name) => $"{name} is entering: choose a color.";

    private static DecisionOption[] Options(CardInstanceId card, Choice choice) => AddAnyManaEffect.AllColours
        .Where(color => color != choice.Except)
        .Select(color => new DecisionOption(color.ToString(), color.ToString(), card)).ToArray();

    /// <summary>Called for every arrival on the battlefield.</summary>
    internal static void Offer(MatchState state, CardInstanceId id, ZoneId from, ZoneId to, IEffectRuntime runtime)
    {
        if (from.Kind == ZoneKind.Battlefield || to.Kind != ZoneKind.Battlefield
            || state.Cards.TryGet(id) is not { IsFaceDown: false } card) return;
        var definition = state.Cards.GetDefinition(id);
        if (Of(definition) is not { } choice) return;
        // A new object: a color chosen for an earlier visit does not carry over (CR 400.7).
        card.TurnBound.RemoveAll(effect => effect.Kind == Marker);
        if (choice.EntersTapped) card.IsTapped = true;
        runtime.CreateDecision(new DecisionRequest(runtime.NewDecisionId(), card.Controller, DecisionKind.ChooseOne,
            Prompt(definition.Name), Options(id, choice), minSelections: 1, maxSelections: 1, abilityId: KeyFor(id)));
    }

    private static CardInstance? CardFor(MatchState state, DecisionRequest request, out Choice? choice)
    {
        choice = null;
        if (!IsQuestion(request) || request.Options is not [{ Card: { } id }, ..] || request.AbilityId != KeyFor(id)
            || state.Cards.TryGet(id) is not { IsFaceDown: false, Zone.Kind: ZoneKind.Battlefield } card
            || card.Controller != request.Player || card.HasTurnBound(Marker)
            || Of(state.Cards.GetDefinition(id)) is not { } printed) return null;
        choice = printed;
        return card;
    }

    internal static DecisionValidation Validate(MatchState state, DecisionRequest request, DecisionAnswer answer)
    {
        var valid = DecisionValidator.Validate(request, answer);
        if (!valid.Success) return valid;
        if (CardFor(state, request, out var choice) is not { } card || request.Kind != DecisionKind.ChooseOne
            || request.MinSelections != 1 || request.MaxSelections != 1 || request.RequiresOrdering
            || request.MoveToZone is not null || request.TapOnArrival
            || request.Prompt != Prompt(state.Cards.GetDefinition(card.Id).Name)
            || !request.Options.SequenceEqual(Options(card.Id, choice!)))
            return DecisionValidation.Fail("That color choice is no longer available.");
        return DecisionValidation.Ok;
    }

    internal static DecisionValidation Apply(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        var valid = Validate(state, request, answer);
        if (!valid.Success) return valid;
        var card = CardFor(state, request, out _)!;
        var color = answer.SelectedOptionIds[0];
        card.TurnBound.Add(new TurnBoundEffect(Marker, color, null));
        runtime.Log($"{request.Player} chooses {color.ToLowerInvariant()} for {state.Cards.GetDefinition(card.Id).Name}.");
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        return DecisionValidation.Ok;
    }
}

/// <summary>"Add one mana of the chosen color.", "Add {C} or one mana of the chosen color." and
/// "Add two mana of the chosen color." (see <see cref="AsEntersColorChoice"/>).</summary>
internal sealed partial class AddChosenColorManaEffect(MagicColors? printed, int amount = 1) : EffectComponent
{
    internal MagicColors? Printed { get; } = printed;
    internal int Amount { get; } = amount;
    public override string Id => (Printed is { } color ? $"mana_chosen_color_or:{color}" : "mana_chosen_color")
        + (Amount == 1 ? "" : $":{Amount}");
    public override string Describe() => Printed is { } color
        ? $"add {{{color.Letter()}}} or one mana of the chosen color"
        : Amount == 1 ? "add one mana of the chosen color" : $"add {Amount} mana of the chosen color";

    [GeneratedRegex(@"\AAdd (?:\{(?<printed>[WUBRG])\} or )?(?<count>one|two|three|\d+) mana of the chosen colou?r\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Body();

    /// <summary>The effect for this activation body, when the card chooses a color as it enters.</summary>
    internal static AddChosenColorManaEffect? Read(string name, IReadOnlyList<string> types, string oracleText, string body)
    {
        if (AsEntersColorChoice.Of(name, types, oracleText) is null || Body().Match(body) is not { Success: true } match) return null;
        var count = match.Groups["count"].Value switch { "one" => 1, "two" => 2, "three" => 3, var digits when int.TryParse(digits, out var n) => n, _ => 0 };
        if (count <= 0) return null;
        if (!match.Groups["printed"].Success) return new AddChosenColorManaEffect(null, count);
        var letter = match.Groups["printed"].Value[0];
        return new AddChosenColorManaEffect(AddAnyManaEffect.AllColours.First(color => color.Letter() == letter), count);
    }

    internal static IReadOnlyList<MagicColors> Colors(MatchState state, CardInstanceId? source, MagicColors? printed)
    {
        var colors = new List<MagicColors>();
        if (printed is { } fixedColor) colors.Add(fixedColor);
        if (source is { } id && AsEntersColorChoice.ChosenColor(state, id) is { } chosen && !colors.Contains(chosen)) colors.Add(chosen);
        return colors;
    }

    public override void Resolve(EffectContext ctx)
    {
        var mode = ctx.ChosenModeOrEmpty(0);
        var colors = Colors(ctx.State, ctx.Resolution.Source, Printed);
        foreach (var color in colors)
        {
            if (colors.Count > 1 && !mode.Equals(color.ToString(), StringComparison.OrdinalIgnoreCase)
                && !mode.Equals(color.Letter().ToString(), StringComparison.OrdinalIgnoreCase)) continue;
            MagicMana.AddProduced(ctx.State, ctx.Controller, ctx.Resolution.Source, color, Amount, ctx.Runtime);
            ctx.Log(Amount == 1
                ? $"{ctx.Controller} adds {{{color.Letter()}}} mana."
                : $"{ctx.Controller} adds {Amount} {{{color.Letter()}}} mana.");
            return;
        }
    }
}
