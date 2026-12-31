// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Flash-permission static abilities read from the battlefield ("You may cast nonland cards as though they
/// had flash.", "Any player may cast Sliver spells as though they had flash.") and one-turn grants from
/// activated/spell effects ("You may cast spells this turn as though they had flash."). Consulted where
/// cast timing is validated in MagicRules.ValidatePlayCard.
/// </summary>
internal static partial class FlashPermissions
{
    internal sealed record Filter(IReadOnlyList<string> Terms)
    {
        public string Key => string.Join("+", Terms);
    }

    private enum Owner { You, AnyPlayer }
    private enum Condition { None, SourceTapped, SourceNameTapped, OpponentCastSpell, OpponentEndStep }

    private sealed record Permission(Filter Filter, Owner Owner, Condition Condition);

    private const string ResourcePrefix = "magic.flash-permission:";

    private static string Key(Filter filter) => ResourcePrefix + filter.Key;

    private static readonly ConcurrentDictionary<string, Permission?> LineCache = new(StringComparer.Ordinal);

    [GeneratedRegex(@"\AYou may cast (?<what>.+?) as though they had flash\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex YouCast();

    [GeneratedRegex(@"\AAny player may (?:cast|play) (?<what>.+?) as though they had flash\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex AnyPlayer();

    [GeneratedRegex(@"\ADuring each opponent's end step, you may cast (?<what>.+?) as though they had flash\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex OpponentEndStep();

    [GeneratedRegex(@"\AAs long as (?<cond>.+?), you may cast (?<what>.+?) as though they had flash\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex Conditional();

    [GeneratedRegex(@"\AYou may cast (?<what>.+?) this turn as though they had flash\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex ThisTurn();

    [GeneratedRegex(@"\AUntil end of turn, you may (?:cast|play) (?<what>.+?) as though they had flash\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex UntilEndOfTurn();

    [GeneratedRegex(@"\A[A-Z][A-Za-z' ]+ (?:--|—) (?=As long as |You may |Any player |During each )", RegexOptions.CultureInvariant)]
    private static partial Regex AbilityWordPrefix();

    internal static bool IsLine(string name, string line) => ReadLine(name, line) is not null;

    internal static bool Has(CardDefinition definition) =>
        definition.OracleText.Split('$').Any(line => IsLine(definition.Name, line));

    private static Permission? ReadLine(string name, string line)
    {
        var text = ExactActivationBody.WithoutReminder(line.Trim()).Trim();
        if (text.Length == 0) return null;
        text = AbilityWordPrefix().Replace(text, string.Empty);
        return LineCache.GetOrAdd(name + "|" + text, _ => Parse(name, text));
    }

    private static Permission? Parse(string name, string text)
    {
        if (YouCast().Match(text) is { Success: true } you && TryParseFilter(you.Groups["what"].Value) is { } youFilter)
            return new Permission(youFilter, Owner.You, Condition.None);
        if (AnyPlayer().Match(text) is { Success: true } any && TryParseFilter(any.Groups["what"].Value) is { } anyFilter)
            return new Permission(anyFilter, Owner.AnyPlayer, Condition.None);
        if (OpponentEndStep().Match(text) is { Success: true } end && TryParseFilter(end.Groups["what"].Value) is { } endFilter)
            return new Permission(endFilter, Owner.You, Condition.OpponentEndStep);
        if (Conditional().Match(text) is { Success: true } conditional && TryParseFilter(conditional.Groups["what"].Value) is { } conditionalFilter)
        {
            var cond = conditional.Groups["cond"].Value.Trim();
            if (cond == "an opponent has cast a spell this turn")
                return new Permission(conditionalFilter, Owner.You, Condition.OpponentCastSpell);
            if (cond == name + " is tapped" || cond == "this creature is tapped")
                return new Permission(conditionalFilter, Owner.You, Condition.SourceTapped);
            return null;
        }
        return null;
    }

    private static Filter? TryParseThisTurn(string body, out bool recognized)
    {
        body = ExactActivationBody.WithoutReminder(body.Trim()).Trim();
        recognized = false;
        if (ThisTurn().Match(body) is { Success: true } thisTurn && TryParseFilter(thisTurn.Groups["what"].Value) is { } f1)
        {
            recognized = true;
            return f1;
        }
        if (UntilEndOfTurn().Match(body) is { Success: true } until && TryParseFilter(until.Groups["what"].Value) is { } f2)
        {
            recognized = true;
            return f2;
        }
        return null;
    }

    internal static Filter? ReadThisTurnBody(string body) => TryParseThisTurn(body, out _);

    internal static Filter? TryParseFilter(string what)
    {
        var parts = what.Trim().Split(" and ", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var terms = new List<string>();
        foreach (var part in parts)
        {
            var term = ParseTerm(part);
            if (term is null) return null;
            terms.Add(term);
        }
        return terms.Count > 0 ? new Filter(terms) : null;
    }

    private static string? ParseTerm(string raw)
    {
        var term = raw.Trim();
        if (term.EndsWith(" with enchant creature", StringComparison.OrdinalIgnoreCase))
            term = term[..^" with enchant creature".Length].Trim();
        var lower = term.ToLowerInvariant();
        if (lower is "spells" or "spell") return "any";
        if (lower is "nonland cards" or "nonland card") return "nonland";
        if (lower is "creature" or "creature cards" or "creature card" or "creature spells" or "creature spell") return "creature";
        if (lower is "green creature cards" or "green creature card" or "green creature spells") return "green-creature";
        if (lower is "artifact" or "artifact spells" or "artifact spell" or "artifact cards" or "artifact card") return "artifact";
        if (lower is "sorcery" or "sorcery cards" or "sorcery card" or "sorcery spells" or "sorcery spell") return "sorcery";
        if (lower is "enchantment" or "enchantment cards" or "enchantment card" or "enchantment spells") return "enchantment";
        if (lower is "instant cards" or "instant card" or "instant spells") return "instant";
        if (lower is "historic spells" or "historic spell") return "historic";
        if (lower is "colorless spells" or "colorless spell" or "colorless cards") return "colorless";
        if (lower is "legendary spells" or "legendary spell" or "legendary cards") return "legendary";
        if (lower is "aura cards" or "aura card" or "aura spells") return "aura";
        var words = term.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 2 && words[1] is "spells" or "cards" or "spell" or "card"
            && char.IsUpper(words[0][0]))
            return "subtype:" + words[0];
        return null;
    }

    internal static bool Allows(MatchState state, PlayerId player, CardDefinition card)
    {
        var turn = state.TurnNumber;
        foreach (var key in ActivePlayerKeys(state, player))
            if (key == "any" || MatchesTerm(card, key)) return true;

        foreach (var permanent in state.Battlefields)
        {
            if (permanent.IsFaceDown || permanent.PhasedOut) continue;
            var definition = state.Cards.GetDefinition(permanent.Id);
            if (!definition.OracleText.Contains("as though they had flash", StringComparison.OrdinalIgnoreCase)) continue;
            foreach (var line in definition.OracleText.Split('$'))
            {
                if (ReadLine(definition.Name, line) is not { } permission) continue;
                if (permission.Owner == Owner.You && permanent.Controller != player) continue;
                if (!MatchesPermissionState(state, permanent, definition, permission)) continue;
                if (permission.Filter.Terms.Any(term => term == "any" || MatchesTerm(card, term))) return true;
            }
        }
        return false;
    }

    private static IEnumerable<string> ActivePlayerKeys(MatchState state, PlayerId player)
    {
        var resources = state.Player(player).Resources;
        foreach (var key in resources.Amounts.Keys)
        {
            if (!key.StartsWith(ResourcePrefix, StringComparison.Ordinal)) continue;
            if (resources[key] != state.TurnNumber) continue;
            yield return key[ResourcePrefix.Length..];
        }
    }

    private static bool MatchesPermissionState(MatchState state, CardInstance source, CardDefinition definition, Permission permission) =>
        permission.Condition switch
        {
            Condition.None => true,
            Condition.SourceTapped or Condition.SourceNameTapped => source.IsTapped,
            Condition.OpponentCastSpell => state.Players.Any(seat => seat.Id != source.Controller
                && SpellCastCounts.OfPlayer(state, seat.Id, false, state.TurnNumber) > 0),
            Condition.OpponentEndStep => source.Controller != state.ActivePlayer && state.Phase == nameof(MagicPhase.End),
            _ => false,
        };

    private static bool MatchesTerm(CardDefinition card, string term) => term switch
    {
        "any" => true,
        "nonland" => !card.HasType(MagicCardTypes.Land),
        "creature" => card.HasType(MagicCardTypes.Creature),
        "green-creature" => card.HasType(MagicCardTypes.Creature) && HasColor(card, "Green"),
        "artifact" => card.HasType(MagicCardTypes.Artifact),
        "sorcery" => card.HasType(MagicCardTypes.Sorcery),
        "enchantment" => card.HasType(MagicCardTypes.Enchantment),
        "instant" => card.HasType(MagicCardTypes.Instant),
        "historic" => card.HasType(MagicCardTypes.Artifact) || card.HasType("Legendary") || card.HasType("Saga"),
        "colorless" => card.ManaColors.Count == 0,
        "legendary" => card.HasType("Legendary"),
        "aura" => AuraAttachment.IsAura(card),
        _ when term.StartsWith("subtype:", StringComparison.Ordinal) => HasSubtype(card, term["subtype:".Length..]),
        _ => false,
    };

    private static bool HasColor(CardDefinition card, string color) =>
        card.ManaColors.Any(value => value.Equals(color, StringComparison.OrdinalIgnoreCase) || value.Equals(color[..1], StringComparison.OrdinalIgnoreCase));

    private static bool HasSubtype(CardDefinition card, string subtype) =>
        card.Types.Any(type => type.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .Any(word => word.Equals(subtype, StringComparison.OrdinalIgnoreCase)));

    internal static void Grant(PlayerState player, Filter filter, int turn) =>
        player.Resources.Set(Key(filter), turn);

    internal static void Grant(EffectContext context, Filter filter) =>
        Grant(context.State.Player(context.Controller), filter, context.State.TurnNumber);

    internal static (IReadOnlyList<ITargetSpec> Targets, IReadOnlyList<IEffect> Effects)? ReadThisTurnActivation(string body) =>
        TryParseThisTurn(body, out _) is { } filter
            ? ([], [new GrantFlashPermissionEffect(filter)])
            : null;
}

/// <summary>"You may cast spells this turn as though they had flash." (Borne Upon a Wind, Emergence Zone).</summary>
internal sealed class GrantFlashPermissionEffect(FlashPermissions.Filter filter) : EffectComponent
{
    internal FlashPermissions.Filter Filter { get; } = filter;

    public override string Id => "grant-flash-permission:" + Filter.Key;
    public override string Describe() => $"you may cast {Filter.Key} spells as though they had flash this turn";

    public override void Resolve(EffectContext ctx)
    {
        FlashPermissions.Grant(ctx, Filter);
        ctx.Log($"{ctx.Controller} may cast spells as though they had flash this turn.");
    }
}
