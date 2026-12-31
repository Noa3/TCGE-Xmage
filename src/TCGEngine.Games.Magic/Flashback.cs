// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Flashback {cost} (CR 702.34): the instant or sorcery may be cast from its owner's graveyard by paying the flashback
/// cost; a spell cast this way is exiled instead of going anywhere else when it leaves the stack.
/// </summary>
internal static partial class Flashback
{
    /// <summary>Card tag of a spell whose flashback cost was paid (set when the cast completes, CR 601.2i).</summary>
    internal const string CastTag = "magic.flashback-cast";

    /// <summary>Turn-bound mark prefix for a granted flashback ("&lt;prefix&gt;mana" pays the card's mana cost, "&lt;prefix&gt;0" is free).</summary>
    internal const string GrantPrefix = "magic.granted-flashback:";

    /// <summary>Gives a graveyard card flashback until end of turn (Snapcaster Mage's grant).</summary>
    internal static void Grant(CardInstance target, int turnNumber, bool free)
    {
        var mark = new TurnBoundEffect(GrantPrefix + (free ? "0" : "mana"), null, turnNumber);
        if (!target.TurnBound.Contains(mark)) target.TurnBound.Add(mark);
    }

    /// <summary>The granted flashback cost currently on a card, or null when it has none this turn.</summary>
    internal static MagicMana.ManaCost? GrantedCost(MatchState state, CardInstance card, CardDefinition definition, MagicCardPool pool)
    {
        foreach (var mark in card.TurnBound)
        {
            if (mark.ExpiresOnTurn != state.TurnNumber || !mark.Kind.StartsWith(GrantPrefix, StringComparison.Ordinal)) continue;
            return mark.Kind[GrantPrefix.Length..] == "0" ? new MagicMana.ManaCost(0, []) : pool.GetManaCost(definition);
        }
        return null;
    }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, TargetSpec> GrantSpecs = new(StringComparer.Ordinal);

    /// <summary>"Target &lt;kind&gt; card in your graveyard" for a flashback grant.</summary>
    internal static TargetSpec GraveyardSpec(string kind) => GrantSpecs.GetOrAdd(kind, static kind => new TargetSpec(
        $"target {kind} card in your graveyard",
        (state, chooser, id) => state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Graveyard, IsToken: false } card
            && card.Owner == chooser && MatchesKind(state.Cards.GetDefinition(id), kind)));

    private static bool MatchesKind(CardDefinition definition, string kind) => kind switch
    {
        "instant or sorcery" => definition.HasType(MagicCardTypes.Instant) || definition.HasType(MagicCardTypes.Sorcery),
        "sorcery" => definition.HasType(MagicCardTypes.Sorcery),
        "instant" => definition.HasType(MagicCardTypes.Instant),
        _ => false,
    };

    // "Harmonize {cost}" (CR 702.180) is cast from the graveyard and exiled the same way; its optional tap to reduce the cost is
    // not offered (declining it is always legal).
    [GeneratedRegex(@"\A(?:Flashback|Harmonize)[\u2014\u2013 -]*(?<cost>(?:\{(?:\d{1,2}|[WUBRG])\})+)(?:, Discard (?<discard>X) cards)?(?:, Pay (?<life>\d+) life)?\.?(?:\s*(?:<i>)?\([^()]*\)(?:</i>)?)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex Line();

    /// <summary>Whether the printed flashback cost also discards X cards ("Flashback {R}{R}, Discard X cards.", Conflagrate).</summary>
    internal static bool DiscardsX(CardDefinition definition)
    {
        if (!definition.HasType(MagicCardTypes.Instant) && !definition.HasType(MagicCardTypes.Sorcery)) return false;
        foreach (var field in definition.OracleText.Split('$'))
            if (Line().Match(field.Trim()) is { Success: true } match && match.Groups["discard"].Success) return true;
        return false;
    }

    // Keyword fields that work from another zone and are not part of the spell's own instructions.
    [GeneratedRegex(@"\A(?:(?:Flashback|Harmonize)[\u2014\u2013 -]*(?:\{[^}]+\})+(?:, Discard X cards)?(?:, Pay \d+ life)?\.?|(?:Kicker|Buyback|Transmute|(?:[A-Z][a-z]+ )?[Cc]ycling|[A-Z][a-z]+cycling|Basic landcycling) (?:\{[^}]+\})+|Split second|Fuse\s*(?:<i>)?\(You may cast one or both halves of this card from your hand\.\)(?:</i>)?)(?:\s*(?:<i>)?\([^()]*\)(?:</i>)?)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex OtherZoneField();

    internal static bool IsLine(string line) => Line().IsMatch(line.Trim());

    // "Flashback-Sacrifice three creatures." (Dread Return): the flashback cost is sacrificed creatures, not mana.
    [GeneratedRegex(@"\AFlashback[\u2014\u2013 -]*Sacrifice (?<n>two|three|four|five) creatures\.(?:\s*(?:<i>)?\([^()]*\)(?:</i>)?)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex SacrificeLine();

    internal static bool IsSacrificeLine(string line) => SacrificeLine().IsMatch(line.Trim());

    /// <summary>How many creatures the printed flashback sacrifice cost requires, or zero.</summary>
    internal static int SacrificeCountOf(CardDefinition definition)
    {
        if (!definition.HasType(MagicCardTypes.Instant) && !definition.HasType(MagicCardTypes.Sorcery)) return 0;
        foreach (var field in definition.OracleText.Split('$'))
            if (SacrificeLine().Match(field.Trim()) is { Success: true } match)
                return match.Groups["n"].Value switch { "two" => 2, "three" => 3, "four" => 4, _ => 5 };
        return 0;
    }

    [GeneratedRegex(@"\AFuse\s*(?:<i>)?\(You may cast one or both halves of this card from your hand\.\)(?:</i>)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex FuseLine();

    /// <summary>The fuse reminder line: layout only, the split-face readers own the halves.</summary>
    internal static bool IsFuseLine(string line) => FuseLine().IsMatch(line.Trim());

    [GeneratedRegex(@"\A[^:$]+: Return (?:~|this card) from your graveyard to your hand\.(?: Activate (?:this ability )?only [^.$]+\.)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex GraveyardSelfReturnActivation();

    // Cascade is a cast trigger read beside the spell (Cascade), not part of the spell's own program.
    internal static bool IsOtherZoneField(string line, string name = "") => OtherZoneField().IsMatch(line.Trim()) || IsSacrificeLine(line) || PitchCast.IsLine(line) || Flare.IsLine(line) || FoilCast.IsLine(line, name) || InvigorateAlt.IsLine(line) || BeforeBlockersCast.IsLine(line, name) || Splice.IsLine(line) || Teamwork.IsLine(line) || SpendOnlyX.IsLine(line) || DiscardOrPay.IsLine(line, name) || CastSacrifice.IsLine(line, name) || CastReturn.IsLine(line, name) || CastTapOrPay.IsLine(line, name) || RevealCastCost.IsLine(line, name) || ExileCastCost.IsLine(line, name) || GiftCost.IsLine(line) || LifeInsteadCost.IsLine(line, name) || RaidAltCast.IsLine(line) || RecoverTriggers.IsLine(line) || Dredge.IsLine(line) || Cascade.IsLine(line)
        || Madness.IsLine(line) || Suspend.IsLine(line) || Escape.IsLine(line) || Plot.IsLine(line) || Foretell.IsLine(line) || JumpStart.IsLine(line) || Retrace.IsLine(line) || Multikicker.IsReplicateLine(line) || ConditionalAlternativeCost.IsLine(line) || Casualty.IsLine(line) || Conspire.IsLine(line) || Mayhem.IsLine(line) || Assist.IsLine(line) || Sneak.IsLine(line) || Emerge.IsLine(line) || WebSlinging.IsLine(line) || BorderpostAltCost.IsLine(line) || Epic.IsLine(line) || Bargain.IsLine(line) || OracleInterpreter.IsReinforceLine(line) || Convoke.IsLine(line) || Rebound.IsLine(line) || Storm.IsLine(line) || Impending.IsLine(line)
        // "When you cycle ~, ...": a trigger of the cycled card in its graveyard (DiscardTriggers), not part of the spell - only when
        // that trigger reads, or an unread trigger line would drop out of the spell's coverage.
        || name.Length > 0 && DiscardTriggers.ReadsSelfCycle(name, line)
        // "{2}{R}{R}{R}: Return ~ from your graveyard to your hand." works from the graveyard (GraveyardActivations).
        || name.Length > 0 && GraveyardSelfReturnActivation().IsMatch(line.Trim().Replace(name, "~", StringComparison.Ordinal))
        // "This spell costs {2} less to cast if you control a Wizard." is a cost rule (SelfCostCounting), not an instruction.
        || name.Length > 0 && SelfCostCounting.Read(name, line) is not null
        // "When you cast this spell, ..." is the spell's own cast trigger (SelfCastTriggers), not part of its program.
        || name.Length > 0 && SelfCastTriggers.Read(new XmageCard { Name = name, Types = [MagicCardTypes.Instant] }, line.Trim(), "probe") is not null
        // "If ~ would be put into a graveyard from anywhere, ... shuffle it into its owner's library instead." (ShuffleInsteadOfGraveyard)
        || name.Length > 0 && (ShuffleInsteadOfGraveyard.IsLine(name, line) || ExileInsteadOfGraveyard.IsLine(name, line));

    /// <summary>The spell's own fields, without its flashback and cycling fields.</summary>
    internal static string SpellText(string oracleText, string name = "") =>
        string.Join("$", oracleText.Split('$').Where(field => field.Trim().Length > 0 && !IsOtherZoneField(field, name)));

    internal static bool HasOtherZoneFields(string oracleText, string name = "") => oracleText.Split('$').Any(field => IsOtherZoneField(field, name));

    /// <summary>The flashback mana cost an instant or sorcery prints, or null.</summary>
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

    /// <summary>"Flashback {cost}, Pay N life." (Deep Analysis): the life part of the printed flashback cost, or zero.</summary>
    internal static int LifeCostOf(CardDefinition definition)
    {
        if (!definition.HasType(MagicCardTypes.Instant) && !definition.HasType(MagicCardTypes.Sorcery)) return 0;
        foreach (var field in definition.OracleText.Split('$'))
            if (Line().Match(field.Trim()) is { Success: true } match && match.Groups["life"].Success
                && int.TryParse(match.Groups["life"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var life))
                return life;
        return 0;
    }
}

public sealed partial class MagicRules
{
    /// <summary>CR 702.34a: a spell cast with flashback is exiled instead of going anywhere else when it leaves the stack.</summary>
    public ZoneId ReplaceDestination(MatchState state, CardInstanceId card, ZoneId from, ZoneId to)
    {
        // Oathbreaker (rules page 906.10): an answer its owner gave before a state-based move (MagicRules.OathbreakerReturns.cs).
        to = ReplaceOathbreakerDestination(state, card, from, to);
        // CR 903.9b / Oathbreaker 906.10: an answer given before a resolution moved the card (MagicRules.CommanderMoveQuestions.cs).
        to = ReplaceCommanderMoveDestination(state, card, to);
        var destination = ReplaceDestinationCore(state, card, from, to);
        // "If ~ would be put into a graveyard from anywhere, ... shuffle it into its owner's library instead." (ShuffleInsteadOfGraveyard)
        if (destination.Kind == ZoneKind.Graveyard && state.Cards.TryGet(card) is { IsToken: false } shuffled
            && ShuffleInsteadOfGraveyard.Has(state.Cards.GetDefinition(card)))
        {
            shuffled.Tags.Add(ShuffleInsteadOfGraveyard.Tag);
            return ReplaceSignatureSpellDestination(state, card, ZoneId.Of(ZoneKind.Library, shuffled.Owner));
        }
        // "If that card would be put into a graveyard this turn, exile it instead." (Dire Fleet Daredevil, ExiledCardGrant).
        if (destination.Kind == ZoneKind.Graveyard && state.Cards.TryGet(card) is { IsToken: false } thisTurn
            && ExiledCardGrant.ExilesInstead(state, thisTurn))
            return ReplaceSignatureSpellDestination(state, card, ZoneId.Of(ZoneKind.Exile, thisTurn.Owner));
        // "If ~ would be put into a graveyard from anywhere, exile it instead." (ExileInsteadOfGraveyard)
        if (destination.Kind == ZoneKind.Graveyard && state.Cards.TryGet(card) is { IsToken: false } exiled
            && ExileInsteadOfGraveyard.Has(state.Cards.GetDefinition(card)))
            return ReplaceSignatureSpellDestination(state, card, ZoneId.Of(ZoneKind.Exile, exiled.Owner));
        // Static death replacements and graveyard-arrival exiles (ZoneChangeReplacements).
        if (destination.Kind == ZoneKind.Graveyard
            && ZoneChangeReplacements.Replace(state, card, from, destination) is var replaced && replaced != destination)
            return ReplaceSignatureSpellDestination(state, card, replaced);
        // Oathbreaker's Signature Spell goes to the command zone ahead of every other replacement (MagicRules.Oathbreaker.cs).
        return ReplaceSignatureSpellDestination(state, card, destination);
    }

    private ZoneId ReplaceDestinationCore(MatchState state, CardInstanceId card, ZoneId from, ZoneId to)
    {
        // A source leaving the battlefield ends the untap locks it holds "for as long as you control" it (ControlLockedTap).
        if (from.Kind == ZoneKind.Battlefield && to.Kind != ZoneKind.Battlefield) ControlLockedTap.Forget(state, card);
        // A permanent entering anew carries no X from an earlier cast (CastX, CR 400.7).
        if (to.Kind == ZoneKind.Battlefield && from.Kind != ZoneKind.Battlefield && state.Cards.TryGet(card) is { } entering) CastX.Clear(entering);
        // A card that leaves exile is a new object: no end-step return or rebound cast is owed to it any more (CR 400.7).
        if (from.Kind == ZoneKind.Exile && to.Kind != ZoneKind.Exile && state.Cards.TryGet(card) is { } leftExile)
        {
            // Nor a permission to cast or play it from exile, nor its link to the permanent that exiled it "until" (CR 400.7).
            ImpulsePermission.Forget(leftExile);
            ExileUntilSourceLeavesEffect.Unlink(state, card);
        }
        if (from.Kind == ZoneKind.Exile && state.Cards.TryGet(card) is { } leavingExile)
            leavingExile.Tags.RemoveWhere(tag => tag.StartsWith(Flicker.ReturnPrefix, StringComparison.Ordinal) || tag == SelfDelayedFlicker.TappedTag
                || tag.StartsWith(SelfDelayedFlicker.ControllerPrefix, StringComparison.Ordinal)
                || tag.StartsWith(Rebound.ExiledPrefix, StringComparison.Ordinal) || tag == Rebound.PendingTag && to.Kind != ZoneKind.Stack);
        // CR 702.35a: a discarded madness card is discarded into exile instead.
        if (from.Kind == ZoneKind.Hand && to.Kind == ZoneKind.Graveyard && state.Cards.TryGet(card) is { IsToken: false } discarded
            && Madness.Has(state.Cards.GetDefinition(card)) && _pool.GetTriggeredAbilities(state.Cards.GetDefinition(card)).Any(Madness.IsMadness))
        {
            discarded.Tags.Add(Madness.Tag);
            return ZoneId.Of(ZoneKind.Exile, discarded.Owner);
        }
        if (from.Kind == ZoneKind.Battlefield)
        {
            // CR 702.176b: a permanent with a finality counter is exiled instead of going to the graveyard.
            if (to.Kind == ZoneKind.Graveyard && state.Cards.TryGet(card) is { IsToken: false } finality
                && finality.CounterTotal(MagicCounters.Finality) > 0)
                return ZoneId.Of(ZoneKind.Exile, finality.Owner);
            // "If that creature would die this turn, exile it instead." (ExileIfDies)
            if (to.Kind == ZoneKind.Graveyard && state.Cards.TryGet(card) is { } dying && ExileIfDies.Marked(state, dying))
                return ZoneId.Of(ZoneKind.Exile, dying.Owner);
            return UnearthedDestination(state, card, from, to);
        }
        // CR 702.88a: a rebounding spell that leaves the stack other than by resolving (countered) is not exiled.
        if (from.Kind == ZoneKind.Stack && state.Cards.TryGet(card) is { } leaving)
        {
            leaving.Tags.Remove(Rebound.CastTag);
            // The cast origin belongs to the spell only (CastFromCondition).
            foreach (var origin in leaving.Tags.Where(tag => tag.StartsWith(CastFromCondition.TagPrefix, StringComparison.Ordinal)).ToArray()) leaving.Tags.Remove(origin);
        }
        if (from.Kind == ZoneKind.Stack && state.Cards.TryGet(card) is { } aftermathed && aftermathed.Tags.Remove(AftermathCast.Tag))
            return to.Kind == ZoneKind.Exile ? to : ZoneId.Of(ZoneKind.Exile, aftermathed.Owner);
        // CR 722.2a: a prepare copy that was cast ceases to exist as it leaves the stack; it is
        // left inert in exile (its tag retired) rather than becoming a graveyard card.
        if (from.Kind == ZoneKind.Stack && state.Cards.TryGet(card) is { } preparedCopy
            && preparedCopy.Tags.Any(tag => tag.StartsWith(PrepareSpells.CopyTagPrefix, StringComparison.Ordinal)))
        {
            preparedCopy.Tags.RemoveWhere(tag => tag.StartsWith(PrepareSpells.CopyTagPrefix, StringComparison.Ordinal));
            return to.Kind == ZoneKind.Exile ? to : ZoneId.Of(ZoneKind.Exile, preparedCopy.Owner);
        }
        if (from.Kind != ZoneKind.Stack || state.Cards.TryGet(card) is not { } moving || !moving.Tags.Remove(Flashback.CastTag)) return to;
        return to.Kind == ZoneKind.Exile ? to : ZoneId.Of(ZoneKind.Exile, moving.Owner);
    }

    private bool IsFlashbackCast(MatchState state, CardInstance card, CardDefinition definition, PlayerId player) =>
        card.Zone == ZoneId.Of(ZoneKind.Graveyard, player) && card.Owner == player
        && (Flashback.CostOf(definition) is not null || Flashback.SacrificeCountOf(definition) > 0
            || Flashback.GrantedCost(state, card, definition, _pool) is not null);

    // Graveyard casts: one offer per target combination of the spell's own program.
    private IEnumerable<LegalAction> GetFlashbackActions(MatchState state, PlayerId player)
    {
        foreach (var id in state.Zone(ZoneId.Of(ZoneKind.Graveyard, player)).Order.ToArray())
        {
            var def = state.Cards.GetDefinition(id);
            var granted = Flashback.GrantedCost(state, state.Cards.Get(id), def, _pool) is not null;
            // Conflagrate: the flashback cost is {R}{R} plus discarding X cards for the announced X.
            if (!granted && ConflagrateRecipe.Matches(def) && _pool.HasSpell(def.Id))
            {
                var handCards = state.Zone(ZoneId.Of(ZoneKind.Hand, player)).Order.Where(candidate => candidate != id).ToArray();
                var offered = 0;
                foreach (var target in EnumerateTargetCombinations(state, _pool.GetTargetSpecs(def), Teams, id))
                foreach (var amount in Enumerable.Range(0, handCards.Length + 1))
                foreach (var combo in ConflagrateRecipe.Combinations(handCards, amount))
                {
                    if (++offered > 512) break;
                    var cast = new PlayCardAction { Player = player, Card = id, Targets = target.Cards, StackTargets = target.Stack,
                        PlayerTargets = target.Players, ChosenModes = [XValue.Choice(amount), ConflagrateRecipe.Choice], ChosenCostCards = combo };
                    if (Validate(state, cast).Accepted) yield return new LegalAction(cast, $"Flashback {def.Name}", def.Name);
                }
                continue;
            }
            var sacrificeCount = granted ? 0 : Flashback.SacrificeCountOf(def);
            if ((Flashback.CostOf(def) is null && !granted && sacrificeCount == 0)
                || !_pool.HasSpell(def.Id) || RequiresX(def)) continue;
            foreach (var target in EnumerateTargetCombinations(state, _pool.GetTargetSpecs(def), Teams, id))
            {
                if (sacrificeCount == 0)
                {
                    var cast = new PlayCardAction { Player = player, Card = id, Targets = target.Cards, StackTargets = target.Stack,
                        PlayerTargets = target.Players };
                    if (Validate(state, cast).Accepted) yield return new LegalAction(cast, $"Flashback {def.Name}", def.Name);
                    continue;
                }
                // Dread Return: each choice of sacrificed creatures is its own offer.
                var victims = state.Battlefields
                    .Where(card => card.Controller == player && card.Id != id && HasCurrentType(state, card.Id, MagicCardTypes.Creature))
                    .OrderBy(card => card.Id.Value).Select(card => card.Id).ToArray();
                var offered = 0;
                foreach (var combo in SacrificeCombinations(victims, sacrificeCount))
                {
                    if (++offered > 512) break;
                    var cast = new PlayCardAction { Player = player, Card = id, Targets = target.Cards, StackTargets = target.Stack,
                        PlayerTargets = target.Players, ChosenCostCards = combo };
                    if (Validate(state, cast).Accepted) yield return new LegalAction(cast, $"Flashback {def.Name}", def.Name);
                }
            }
        }
    }

    private static IEnumerable<IReadOnlyList<CardInstanceId>> SacrificeCombinations(CardInstanceId[] items, int count)
    {
        if (count <= 0) { yield return []; yield break; }
        for (var i = 0; i <= items.Length - count; i++)
            foreach (var rest in SacrificeCombinations(items[(i + 1)..], count - 1))
                yield return [items[i], .. rest];
    }
}
