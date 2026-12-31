// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// "As ~ enters the battlefield, choose a creature type." (CR 614.12; Cavern of Souls cycle): the choice
/// is a fact of the permanent, stored by <see cref="CreatureTypeChoice"/> like every other chosen type,
/// and read by <see cref="AddChosenTypeManaEffect"/>. Same timing as <see cref="AsEntersColorChoice"/>:
/// the permanent enters and its controller answers before anything else can happen.
/// </summary>
internal static partial class AsEntersCreatureTypeChoice
{
    internal const string Prefix = "magic.as-enters-creature-type:";

    [GeneratedRegex(@"\AAs (?<who>.+?) enters(?: the battlefield)?, choose a creature type\.\z",
        RegexOptions.CultureInvariant)]
    private static partial Regex Clause();

    internal static bool Read(string name, IReadOnlyList<string> types, string line)
    {
        if (Clause().Match(line.Trim()) is not { Success: true } match) return false;
        var who = match.Groups["who"].Value;
        if (who == name) return true;
        // Reprint wording names the card by its type instead ("As this artifact enters...",
        // "As this land enters..."): the noun must be one of the card's own types.
        return who.StartsWith("this ", StringComparison.OrdinalIgnoreCase)
            && (who[5..].Equals("permanent", StringComparison.OrdinalIgnoreCase) && MagicCardTypes.IsPermanent(types)
                || types.Any(type => type.Equals(who[5..], StringComparison.OrdinalIgnoreCase)));
    }

    internal static bool Of(string name, IReadOnlyList<string> types, string oracleText) =>
        oracleText.Split('$').Any(line => Read(name, types, line));

    internal static bool Of(CardDefinition definition) => Of(definition.Name, definition.Types, definition.OracleText);

    internal static bool IsQuestion(DecisionRequest request) => request.AbilityId?.StartsWith(Prefix, StringComparison.Ordinal) == true;

    private static string KeyFor(CardInstanceId card) => Prefix + card.Value.ToString(CultureInfo.InvariantCulture);

    private static string Prompt(string name) => $"{name} is entering: choose a creature type.";

    private static DecisionOption[] Options(CardInstanceId card) =>
        CreatureTypes.All.Select(type => new DecisionOption(type, type, card)).ToArray();

    /// <summary>Called for every arrival on the battlefield.</summary>
    internal static void Offer(MatchState state, CardInstanceId id, ZoneId from, ZoneId to, IEffectRuntime runtime)
    {
        if (from.Kind == ZoneKind.Battlefield || to.Kind != ZoneKind.Battlefield
            || state.Cards.TryGet(id) is not { IsFaceDown: false } card) return;
        var definition = state.Cards.GetDefinition(id);
        // The Herald's Horn program (ChosenTypeEntry) owns its entry choice on every entry path
        // (cast, reanimation, warp); this offer is for the remaining choose-a-type permanents.
        if (!Of(definition) || ChosenTypeEntry.HasProgram(definition)) return;
        // A new object: a type chosen for an earlier visit does not carry over (CR 400.7).
        card.TurnBound.RemoveAll(effect => effect.Kind == CreatureTypeChoice.Kind);
        runtime.CreateDecision(new DecisionRequest(runtime.NewDecisionId(), card.Controller, DecisionKind.ChooseOne,
            Prompt(definition.Name), Options(id), minSelections: 1, maxSelections: 1, abilityId: KeyFor(id)));
    }

    private static CardInstance? CardFor(MatchState state, DecisionRequest request)
    {
        if (!IsQuestion(request) || request.Options is not [{ Card: { } id }, ..] || request.AbilityId != KeyFor(id)
            || state.Cards.TryGet(id) is not { IsFaceDown: false, Zone.Kind: ZoneKind.Battlefield } card
            || card.Controller != request.Player || CreatureTypeChoice.Of(state, id) is not null
            || !Of(state.Cards.GetDefinition(id))) return null;
        return card;
    }

    internal static DecisionValidation Validate(MatchState state, DecisionRequest request, DecisionAnswer answer)
    {
        var valid = DecisionValidator.Validate(request, answer);
        if (!valid.Success) return valid;
        if (CardFor(state, request) is not { } card || request.Kind != DecisionKind.ChooseOne
            || request.MinSelections != 1 || request.MaxSelections != 1 || request.RequiresOrdering
            || request.MoveToZone is not null || request.TapOnArrival
            || request.Prompt != Prompt(state.Cards.GetDefinition(card.Id).Name)
            || !request.Options.SequenceEqual(Options(card.Id)))
            return DecisionValidation.Fail("That creature type choice is no longer available.");
        return DecisionValidation.Ok;
    }

    internal static DecisionValidation Apply(MatchState state, DecisionRequest request, DecisionAnswer answer, IEffectRuntime runtime)
    {
        var valid = Validate(state, request, answer);
        if (!valid.Success) return valid;
        var card = CardFor(state, request)!;
        var type = answer.SelectedOptionIds[0];
        CreatureTypeChoice.Choose(state, card.Id, type);
        runtime.Log($"{request.Player} chooses {type} for {state.Cards.GetDefinition(card.Id).Name}.");
        runtime.Emit(new DecisionMadeEvent(request.Id, request.Player, request.Kind.ToString()));
        return DecisionValidation.Ok;
    }
}

/// <summary>
/// "Add one mana of any colour. Spend this mana only to cast a creature spell of the chosen type."
/// (Unclaimed Territory) and the Secluded Courtyard form that also pays for abilities of creatures of
/// the chosen type: the restriction text is built from the type chosen as the source entered, so the
/// ordinary restricted-pool payment rules apply unchanged.
/// </summary>
internal sealed class AddChosenTypeManaEffect(bool abilitiesToo, bool uncounterable = false) : EffectComponent
{
    internal bool AbilitiesToo { get; } = abilitiesToo;
    internal bool Uncounterable { get; } = uncounterable;
    public override string Id => AbilitiesToo ? "mana-chosen-type:abilities" : "mana-chosen-type:spells";
    public override string Describe() => AbilitiesToo
        ? "add one mana of any colour; spend this mana only to cast a creature spell of the chosen type or activate an ability of a creature of the chosen type"
        : "add one mana of any colour; spend this mana only to cast a creature spell of the chosen type"
            + (Uncounterable ? ", and that spell can't be countered" : "");

    internal string RestrictionFor(string chosenType)
    {
        var restriction = AbilitiesToo
            ? $"to cast a {chosenType} spell or to activate abilities of {chosenType} creatures"
            : $"to cast a {chosenType} spell";
        return Uncounterable ? restriction + SpendManaRider.UncounterableSuffix : restriction;
    }

    public override void Resolve(EffectContext ctx)
    {
        var chosen = CreatureTypeChoice.Of(ctx.State, ctx.Resolution.Source);
        if (chosen is null)
        {
            ctx.Log($"{ctx.Resolution.Source} has no chosen creature type yet; it adds no mana.");
            return;
        }
        new RestrictedManaEffect(RestrictionFor(chosen), [new AddAnyManaEffect()]).Resolve(ctx);
    }
}
