// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.XMage.Bridge;

/// <summary>What a host bot does next: an action, an answer, a concession, or nothing yet.</summary>
public abstract record XmageBotMove(string Why)
{
    /// <summary>Use an offered action (<see cref="XmageGameRoom.Submit"/>): a land, a spell, a mana source, a pass.</summary>
    public sealed record Act(GameAction Action, string Why) : XmageBotMove(Why);

    /// <summary>Answer the open decision with these option ids (<see cref="XmageGameRoom.Answer"/>).</summary>
    public sealed record Answer(DecisionId Decision, IReadOnlyList<string> Options, string Why) : XmageBotMove(Why);

    /// <summary>Give the game up, and tell the host why.</summary>
    public sealed record Concede(string Why) : XmageBotMove(Why);

    /// <summary>Nothing to do: no decision is open for this seat.</summary>
    public sealed record Wait(string Why) : XmageBotMove(Why);
}

/// <summary>What a host bot remembers between two views: what it cast, how it blocks, how often it was asked.</summary>
public sealed class XmageHostBotMemory
{
    /// <summary>The rules text of the spell the bot cast last, which is what its next target dialog is about.</summary>
    public string? LastCastText { get; set; }

    /// <summary>The name of that spell, for the trace.</summary>
    public string? LastCastName { get; set; }

    /// <summary>The turn the last spell was cast on; the memory is not trusted on a later turn.</summary>
    public int LastCastTurn { get; set; } = -1;

    /// <summary>Blocks planned this combat: blocker to attacker.</summary>
    public Dictionary<CardInstanceId, CardInstanceId> BlockPlan { get; } = new();

    /// <summary>The turn the block plan was made on.</summary>
    public int BlockPlanTurn { get; set; } = -1;

    /// <summary>The blocker sent last, which XMage's "Select attacker to block" dialog is about.</summary>
    public CardInstanceId? LastBlocker { get; set; }

    /// <summary>How often each card was tried this turn, so a cast XMage keeps cancelling is not tried forever.</summary>
    public Dictionary<CardInstanceId, int> TriedThisTurn { get; } = new();

    /// <summary>The turn <see cref="TriedThisTurn"/> counts for.</summary>
    public int TriedTurn { get; set; } = -1;

    /// <summary>How often the same question was asked in the same step: the loop guard.</summary>
    public Dictionary<string, int> Repeats { get; } = new(StringComparer.Ordinal);

    /// <summary>How many mulligans the bot took this game.</summary>
    public int Mulligans { get; set; }

    /// <summary>The highest repeat count seen, for the run's evidence.</summary>
    public int MaxRepeat { get; private set; }

    internal int Count(string key)
    {
        Repeats.TryGetValue(key, out var seen);
        Repeats[key] = ++seen;
        if (seen > MaxRepeat) MaxRepeat = seen;
        return seen;
    }
}

/// <summary>
/// The host bot's play: a simple, robust heuristic written against the bridge's own projection - the
/// <see cref="PlayerView"/> with its offers and its decision, exactly what a human client of the bridge reads.
/// </summary>
/// <remarks>
/// <para>
/// <b>It never stalls.</b> Every decision gets an answer: a reading of it when the policy understands it, and the
/// safest legal default when it does not (the "no" of a yes/no, nothing where nothing may be chosen, else the first
/// options). A question XMage asks again and again in one step is answered with the default after
/// <see cref="FallbackAfter"/> repeats, and after <see cref="ConcedeAfter"/> the bot concedes and says why, because a
/// game that cannot go on is worse for the people at the table than a bot that leaves it.
/// </para>
/// <para>
/// <b>What it plays.</b> A land each turn; the most expensive spell XMage offers (XMage offers only what the
/// bot's untapped mana can pay), removal and burn only with a worthwhile target; mana paid with the sources that
/// make the colours the cost names; attacks no blocker punishes; blocks that kill or survive, trades that are not
/// worse, chumps only when the attack would be lethal; burn at the face when it is lethal; mulligans by land count.
/// </para>
/// </remarks>
public static class XmageHostBotPolicy
{
    /// <summary>Repeats of one question in one step after which the bot answers with the safest default.</summary>
    public const int FallbackAfter = 12;

    /// <summary>Repeats after which the bot concedes: XMage is in a loop the bot cannot leave.</summary>
    public const int ConcedeAfter = 60;

    /// <summary>The next move for this view, or <see cref="XmageBotMove.Wait"/> when nothing is asked of this seat.</summary>
    public static XmageBotMove Decide(PlayerView view, XmageHostBotMemory memory)
    {
        if (memory.TriedTurn != view.TurnNumber)
        {
            memory.TriedTurn = view.TurnNumber;
            memory.TriedThisTurn.Clear();
        }

        // A question is a decision; the priority window is offers with a pass among them and no decision.
        var decision = view.PendingDecisions.FirstOrDefault();
        if (decision is null && !MayPass(view)) return new XmageBotMove.Wait("no question is open for this seat");

        var asked = decision?.Prompt ?? "priority";
        var repeats = memory.Count($"{view.TurnNumber}|{view.Phase}|{view.PhaseStep}|{decision?.Kind}|{asked}");
        if (repeats > ConcedeAfter)
            return new XmageBotMove.Concede($"XMage asked \"{asked}\" {repeats} times in one step and the bot "
                + "found no answer that moves the game on");
        if (decision is null)
            return repeats > FallbackAfter ? Default(view, null, $"asked {repeats} times: pass") : Priority(view, memory);
        if (repeats > FallbackAfter) return Fallback(view, decision, memory, repeats);

        return decision.Kind switch
        {
            DecisionKind.YesNo => YesNo(view, decision, memory),
            DecisionKind.ChooseAmount => Amount(decision),
            DecisionKind.ChooseOne => One(view, decision, memory),
            DecisionKind.PayMana => PayMana(view, decision),
            DecisionKind.SelectAttackers => Attack(view, decision),
            DecisionKind.SelectBlockers => Block(view, decision, memory),
            _ => Cards(view, decision, memory),
        };
    }

    /// <summary>Whether XMage's priority window is open for this seat: the one moment a pass is on offer.</summary>
    public static bool MayPass(PlayerView view) => Pass(view) is not null;

    /// <summary>The safest legal answer to a decision, whatever it asks; without one, the pass of the priority window.</summary>
    public static XmageBotMove Default(PlayerView view, DecisionView? decision, string why)
    {
        if (decision is null)
            return Pass(view) is { } pass ? new XmageBotMove.Act(pass, why) : new XmageBotMove.Wait("nothing is asked of this seat");
        var enabled = decision.Options.Where(option => option.Enabled).ToList();
        if (decision.Kind == DecisionKind.YesNo)
        {
            var no = enabled.FirstOrDefault(option => option.Id == XmagePromptMap.No) ?? enabled.FirstOrDefault();
            return no is null ? new XmageBotMove.Concede("XMage asked a yes/no question with no answer to give")
                : new XmageBotMove.Answer(decision.Id, new[] { no.Id }, why);
        }

        // What can be taken back is: a payment that cannot be made, a target nobody wants. A question that may be left empty is.
        if (decision.Kind == DecisionKind.PayMana || enabled.Any(option => option.Id == DecisionOptions.Decline))
            return new XmageBotMove.Answer(decision.Id, new[] { DecisionOptions.Decline }, why);
        if (decision.MinSelections == 0) return new XmageBotMove.Answer(decision.Id, Array.Empty<string>(), why);
        if (enabled.FirstOrDefault(option => option.Id == XmagePromptMap.KeepHand) is { } keep)
            return new XmageBotMove.Answer(decision.Id, new[] { keep.Id }, why);

        var picked = enabled.Take(Math.Max(1, decision.MinSelections)).Select(option => option.Id).ToList();
        if (picked.Count == 0)
            return new XmageBotMove.Concede($"XMage asked \"{decision.Prompt}\" and offered nothing to choose");
        return new XmageBotMove.Answer(decision.Id, picked, why);
    }

    // ------------------------------------------------------------------ the kinds of question

    private static XmageBotMove Fallback(PlayerView view, DecisionView decision, XmageHostBotMemory memory, int repeats)
    {
        // A forced attack XMage keeps refusing to skip: attack with everything it offers.
        if (decision.Kind == DecisionKind.SelectAttackers)
        {
            var all = decision.Options.Where(option => option.Enabled && option.Card is not null).Select(option => option.Id).ToList();
            if (repeats % 2 == 1 && all.Count > 0)
                return new XmageBotMove.Answer(decision.Id, all, $"asked {repeats} times: attacking with everything");
        }

        // Alternate between the default and the first options, so a dialog that wants "something" gets it.
        if (repeats % 2 == 0)
        {
            var first = decision.Options.Where(option => option.Enabled && option.Id != DecisionOptions.Decline)
                .Take(Math.Max(1, decision.MinSelections)).Select(option => option.Id).ToList();
            if (first.Count > 0) return new XmageBotMove.Answer(decision.Id, first, $"asked {repeats} times: first option");
        }

        return Default(view, decision, $"asked {repeats} times: the safest default");
    }

    private static XmageBotMove YesNo(PlayerView view, DecisionView decision, XmageHostBotMemory memory)
    {
        var yes = decision.Options.FirstOrDefault(option => option.Id == XmagePromptMap.Yes);
        var no = decision.Options.FirstOrDefault(option => option.Id == XmagePromptMap.No);
        if (yes is null || no is null) return Default(view, decision, "a confirmation");

        if (yes.Label == "Mulligan" && no.Label == "Keep") return OpeningHand(view, decision, memory, keep: no.Id, redraw: yes.Id);

        var text = decision.Prompt.ToLowerInvariant();
        string[] costly = { "sacrifice", "discard", "lose ", "pay life", "exile a", "return a land", "skip" };
        var answer = costly.Any(word => text.Contains(word, StringComparison.Ordinal)) ? no : yes;
        return new XmageBotMove.Answer(decision.Id, new[] { answer.Id },
            answer == yes ? "an optional effect: yes" : "an optional effect that costs the bot something: no");
    }

    private static XmageBotMove OpeningHand(PlayerView view, DecisionView decision, XmageHostBotMemory memory, string keep, string redraw)
    {
        var hand = Hand(view);
        var lands = hand.Count(IsLand);
        var good = hand.Count <= 5 || memory.Mulligans >= 2
            || (hand.Count >= 7 ? lands is >= 2 and <= 5 : lands is >= 1 and <= 4);
        if (!good) memory.Mulligans++;
        return new XmageBotMove.Answer(decision.Id, new[] { good ? keep : redraw },
            $"{(good ? "keep" : "mulligan")}: {lands} lands in {hand.Count} cards");
    }

    private static XmageBotMove Amount(DecisionView decision)
    {
        var rows = decision.Options.Where(option => option.Enabled).ToList();
        if (rows.Count == 0) return new XmageBotMove.Concede($"XMage asked for an amount (\"{decision.Prompt}\") with no row");
        // X costs and "any number" pay as much as XMage allows; every other amount as little.
        var most = decision.Prompt.Contains('X') || decision.Prompt.Contains("any number", StringComparison.OrdinalIgnoreCase);
        var row = most ? rows.MaxBy(option => option.Amount)! : rows.MinBy(option => option.Amount)!;
        return new XmageBotMove.Answer(decision.Id, new[] { row.Id }, most ? "the largest amount" : "the smallest amount");
    }

    private static XmageBotMove One(PlayerView view, DecisionView decision, XmageHostBotMemory memory)
    {
        var rows = decision.Options.Where(option => option.Enabled).ToList();
        if (rows.Count == 0) return Default(view, decision, "nothing to choose");
        if (rows.Any(option => option.Id == XmagePromptMap.KeepHand) && rows.Any(option => option.Id == XmagePromptMap.RedrawHand))
            return OpeningHand(view, decision, memory, XmagePromptMap.KeepHand, XmagePromptMap.RedrawHand);

        // A permission dialog (an opponent's rollback request): the bot does not let the game be wound back.
        if (rows.FirstOrDefault(option => option.Label.StartsWith("Deny", StringComparison.OrdinalIgnoreCase)) is { } deny)
            return new XmageBotMove.Answer(decision.Id, new[] { deny.Id }, "permission request: deny");

        // A colour: the one the bot's own cards ask for most.
        var colours = ColourWeights(view);
        var colour = rows.Select(option => (option, weight: colours.TryGetValue(ColourOf(option.Label) ?? "", out var w) ? w : -1))
            .Where(pair => pair.weight >= 0).OrderByDescending(pair => pair.weight).FirstOrDefault();
        if (colour.option is not null)
            return new XmageBotMove.Answer(decision.Id, new[] { colour.option.Id }, $"the colour {colour.option.Label}");

        return new XmageBotMove.Answer(decision.Id, new[] { rows[0].Id }, "the first choice");
    }

    private static XmageBotMove Cards(PlayerView view, DecisionView decision, XmageHostBotMemory memory)
    {
        if (decision.Prompt.StartsWith("Select attacker to block", StringComparison.Ordinal)) return AttackerToBlock(view, decision, memory);
        return Choose(view, decision, memory);
    }

    // ------------------------------------------------------------------ priority

    private static XmageBotMove Priority(PlayerView view, XmageHostBotMemory memory)
    {
        var me = view.Viewer;
        var mine = view.ActivePlayer == me;
        var main = view.Phase is "PrecombatMain" or "PostcombatMain";
        var stackEmpty = view.Stack.Count == 0;
        var hand = Hand(view).ToDictionary(card => card.Id);

        // Only what is played or cast from the hand: an ability that works from there (cycling) is not a spell.
        var fromHand = view.LegalActions
            .Where(offer => offer.Action is PlayCardAction play && hand.ContainsKey(play.Card))
            .Select(offer => (offer, card: hand[((PlayCardAction)offer.Action).Card]))
            .Where(pair => !memory.TriedThisTurn.TryGetValue(pair.card.Id, out var tried) || tried < 2)
            .ToList();

        if (mine && main && stackEmpty)
        {
            var land = fromHand.FirstOrDefault(pair => IsLand(pair.card));
            if (land.offer is not null) return Use(land.offer, land.card, memory, view, "a land for the turn");

            var spell = fromHand.Where(pair => !IsLand(pair.card))
                .Select(pair => (pair.offer, pair.card, score: SpellScore(view, pair.card)))
                .Where(entry => entry.score > 0)
                .OrderByDescending(entry => entry.score)
                .FirstOrDefault();
            if (spell.offer is not null)
                return Use(spell.offer, spell.card, memory, view, $"cast {spell.card.Name} (mana value {ManaValue(spell.card)})");
        }

        // Instants on the opponent's turn: removal at a worthwhile target before its end.
        if (!mine && stackEmpty && view.Phase == "End")
        {
            var instant = fromHand.Where(pair => IsType(pair.card, "Instant") && IsHarmful(pair.card.OracleText))
                .Select(pair => (pair.offer, pair.card, score: SpellScore(view, pair.card)))
                .Where(entry => entry.score > 0).OrderByDescending(entry => entry.score).FirstOrDefault();
            if (instant.offer is not null) return Use(instant.offer, instant.card, memory, view, $"instant {instant.card.Name}");
        }

        return Default(view, null, "nothing better to do: pass");
    }

    private static XmageBotMove Use(LegalAction offer, CardView card, XmageHostBotMemory memory, PlayerView view, string why)
    {
        memory.TriedThisTurn[card.Id] = memory.TriedThisTurn.TryGetValue(card.Id, out var tried) ? tried + 1 : 1;
        if (!IsLand(card))
        {
            memory.LastCastText = card.OracleText;
            memory.LastCastName = card.Name;
            memory.LastCastTurn = view.TurnNumber;
        }

        return new XmageBotMove.Act(offer.Action, why);
    }

    /// <summary>How much the bot wants to cast a spell now; zero or less means not now.</summary>
    private static int SpellScore(PlayerView view, CardView card)
    {
        var value = ManaValue(card) * 10 + 5;
        if (IsType(card, "Creature")) return value + card.Power;
        if (IsHarmful(card.OracleText) && Targets(card.OracleText))
        {
            var damage = Damage(card.OracleText);
            var opponent = Opponent(view);
            if (damage > 0 && opponent is not null && damage >= opponent.Life && Reaches(card.OracleText)) return 1000;
            var foes = Creatures(view, mine: false).ToList();
            if (foes.Count == 0) return damage > 0 && Reaches(card.OracleText) && view.TurnNumber >= 10 ? value : 0;
            if (damage > 0 && !foes.Any(foe => foe.Toughness - foe.Damage <= damage))
                return Reaches(card.OracleText) && view.TurnNumber >= 10 ? value : 0;
            return value + 50;
        }

        if (IsType(card, "Aura") || card.OracleText.Contains("Enchant creature", StringComparison.OrdinalIgnoreCase))
            return Creatures(view, mine: true).Any() ? value : 0;
        return value;
    }

    // ------------------------------------------------------------------ mana

    private static XmageBotMove PayMana(PlayerView view, DecisionView decision)
        => XmagePayment.Choose(decision.Prompt, view, careful: false) is { } source
            ? new XmageBotMove.Act(source.Action, $"pay {string.Concat(XmagePayment.Unpaid(decision.Prompt).Select(symbol => $"{{{symbol}}}"))} with {source.CardName ?? source.Label}")
            // Nothing XMage offers can pay: cancel the spell, never wait.
            : Default(view, decision, "no mana source for the cost: cancel");

    // ------------------------------------------------------------------ combat

    private static XmageBotMove Attack(PlayerView view, DecisionView decision)
    {
        var offered = Offered(view, decision).ToList();
        var opponent = Opponent(view);
        var me = view.Players.FirstOrDefault(player => player.Id == view.Viewer);
        if (offered.Count == 0 || opponent is null)
            return new XmageBotMove.Answer(decision.Id, Array.Empty<string>(), "nobody to attack with");

        var blockers = Creatures(view, mine: false).Where(card => !card.IsTapped).ToList();
        var candidates = offered.Where(card => card.Power > 0).ToList();

        // Lethal: the damage that gets through past the best blocks still kills.
        var total = candidates.Sum(card => card.Power);
        var stopped = candidates.OrderByDescending(card => card.Power).Take(blockers.Count).Sum(card => card.Power);
        if (candidates.Count > 0 && total - stopped >= opponent.Life)
            return new XmageBotMove.Answer(decision.Id, Picks(decision, candidates), $"lethal: {total} power at {opponent.Life} life");

        var attackers = candidates.Where(card => !blockers.Any(blocker =>
                blocker.Power >= card.Toughness - card.Damage && blocker.Toughness > card.Power))
            .ToList();

        // Keep enough at home when the other side can kill the bot next turn.
        var threat = Creatures(view, mine: false).Sum(card => card.Power);
        if (me is not null && threat >= me.Life && attackers.Count > 0)
        {
            var keep = Creatures(view, mine: true).Count() - attackers.Count;
            var needed = Math.Min(Creatures(view, mine: false).Count(card => card.Power > 0), attackers.Count);
            var stay = Math.Max(0, needed - keep);
            attackers = attackers.OrderBy(card => card.Toughness).Take(attackers.Count - stay).ToList();
        }

        return attackers.Count == 0
            ? new XmageBotMove.Answer(decision.Id, Array.Empty<string>(), "no attack no blocker punishes")
            : new XmageBotMove.Answer(decision.Id, Picks(decision, attackers),
                $"attack with {string.Join(", ", attackers.Select(card => card.Name))}");
    }

    private static XmageBotMove Block(PlayerView view, DecisionView decision, XmageHostBotMemory memory)
    {
        var me = view.Players.FirstOrDefault(player => player.Id == view.Viewer);
        var attackers = view.AllKnownCards.Where(card => card.AttackingPlayer is { } attacker && attacker != view.Viewer
                && (card.DefendingPlayer is null || card.DefendingPlayer == view.Viewer))
            .OrderByDescending(card => card.Power).ToList();
        var offered = Offered(view, decision).ToList();

        if (memory.BlockPlanTurn != view.TurnNumber)
        {
            memory.BlockPlan.Clear();
            memory.BlockPlanTurn = view.TurnNumber;
            var free = offered.ToList();
            var incoming = attackers.Sum(card => card.Power);
            foreach (var attacker in attackers)
            {
                var kill = free.Where(blocker => blocker.Power >= attacker.Toughness - attacker.Damage
                        && blocker.Toughness - blocker.Damage > attacker.Power).OrderBy(Value).FirstOrDefault()
                    ?? free.Where(blocker => blocker.Toughness - blocker.Damage > attacker.Power).OrderBy(card => card.Power).FirstOrDefault()
                    ?? free.Where(blocker => blocker.Power >= attacker.Toughness - attacker.Damage && Value(attacker) >= Value(blocker))
                        .OrderBy(Value).FirstOrDefault()
                    ?? (me is not null && incoming >= me.Life ? free.OrderBy(Value).FirstOrDefault() : null);
                if (kill is null) continue;
                free.Remove(kill);
                memory.BlockPlan[kill.Id] = attacker.Id;
                incoming -= attacker.Power;
            }
        }

        var blocking = view.AllKnownCards.SelectMany(card => card.BlockedBy).ToHashSet();
        var pending = memory.BlockPlan.Keys.Where(blocker => !blocking.Contains(blocker)
            && offered.Any(card => card.Id == blocker)).ToList();
        if (pending.Count == 0)
            return new XmageBotMove.Answer(decision.Id, Array.Empty<string>(),
                memory.BlockPlan.Count == 0 ? "no block worth making" : "every planned block is made");

        // One attacker: XMage assigns each blocker by itself, so every blocker goes in one answer. Several: one
        // blocker per answer, because XMage asks which attacker it blocks before taking the next one.
        var send = attackers.Count <= 1 ? pending : pending.Take(1).ToList();
        memory.LastBlocker = send[^1];
        var names = send.Select(id => view.AllKnownCards.FirstOrDefault(card => card.Id == id)?.Name ?? id.ToString());
        return new XmageBotMove.Answer(decision.Id, send.Select(OptionId(decision)).Where(id => id is not null).Select(id => id!).ToList(),
            $"block with {string.Join(", ", names)}");
    }

    private static XmageBotMove AttackerToBlock(PlayerView view, DecisionView decision, XmageHostBotMemory memory)
    {
        if (memory.LastBlocker is { } blocker && memory.BlockPlan.TryGetValue(blocker, out var planned)
            && decision.Options.FirstOrDefault(option => option.Card == planned) is { } row)
            return new XmageBotMove.Answer(decision.Id, new[] { row.Id }, "the attacker the block was planned for");

        var biggest = decision.Options.Where(option => option.Enabled && option.Card is not null)
            .OrderByDescending(option => view.AllKnownCards.FirstOrDefault(card => card.Id == option.Card)?.Power ?? 0)
            .FirstOrDefault();
        return biggest is null ? Default(view, decision, "no attacker to name")
            : new XmageBotMove.Answer(decision.Id, new[] { biggest.Id }, "the strongest attacker");
    }

    // ------------------------------------------------------------------ targets and cards

    private static XmageBotMove Choose(PlayerView view, DecisionView decision, XmageHostBotMemory memory)
    {
        var rows = decision.Options.Where(option => option.Enabled && option.Id != DecisionOptions.Decline).ToList();
        if (rows.Count == 0) return Default(view, decision, "nothing to choose");
        var want = Math.Max(1, decision.MinSelections);
        var optional = decision.MinSelections == 0 || rows.Count < decision.Options.Count;
        var text = decision.Prompt;

        if (text.Contains("discard", StringComparison.OrdinalIgnoreCase))
        {
            var hand = Hand(view).ToDictionary(card => card.Id);
            var lands = hand.Values.Count(IsLand);
            var ranked = rows.OrderBy(option => option.Card is { } id && hand.TryGetValue(id, out var card)
                    ? IsLand(card) ? (lands > 3 ? 0 : 100) : 50 - ManaValue(card)
                    : 200)
                .Take(want).Select(option => option.Id).ToList();
            return new XmageBotMove.Answer(decision.Id, ranked, "discard the card the bot needs least");
        }

        var effect = memory.LastCastTurn == view.TurnNumber ? memory.LastCastText ?? string.Empty : string.Empty;
        var harmful = IsHarmful(effect) || IsHarmful(text)
            || text.Contains("opponent", StringComparison.OrdinalIgnoreCase);
        var helpful = !harmful && (IsHelpful(effect) || text.Contains("you control", StringComparison.OrdinalIgnoreCase));
        var damage = Damage(effect);
        var opponent = Opponent(view);

        var scored = rows.Select(option => (option, score: Score(view, option, harmful || !helpful, damage, opponent)))
            .OrderByDescending(pair => pair.score).ToList();
        var chosen = scored.Take(want).Where(pair => pair.score > int.MinValue / 2 || !optional)
            .Select(pair => pair.option.Id).ToList();
        if (chosen.Count == 0) return Default(view, decision, "no sensible target: choose nothing");
        return new XmageBotMove.Answer(decision.Id, chosen,
            $"{(harmful || !helpful ? "against" : "for")} {string.Join(", ", scored.Take(want).Select(pair => pair.option.Label))}");
    }

    /// <summary>How good a row is as the target of a harmful or a helpful effect.</summary>
    private static int Score(PlayerView view, DecisionOption option, bool harmful, int damage, PlayerViewEntry? opponent)
    {
        if (option.Group == XmagePromptMap.PlayerGroup)
        {
            var player = view.Players.FirstOrDefault(entry => entry.DisplayName == option.Label);
            var self = player is not null && player.Id == view.Viewer;
            if (harmful) return self ? int.MinValue : (damage > 0 && opponent is not null && damage >= opponent.Life ? 10_000 : 10);
            return self ? 20 : int.MinValue;
        }

        var card = option.Card is { } id ? view.AllKnownCards.FirstOrDefault(known => known.Id == id) : null;
        if (card is null) return 0;
        var mine = card.Controller == view.Viewer;
        var creature = IsType(card, "Creature");
        if (harmful)
        {
            if (mine) return int.MinValue / 4 + Value(card);
            var score = Value(card) * 10 + (creature ? 100 : 0);
            if (damage > 0 && creature) score += card.Toughness - card.Damage <= damage ? 1000 : -500;
            return score;
        }

        return mine ? Value(card) * 10 + (creature ? 100 : 0) : int.MinValue / 4;
    }

    // ------------------------------------------------------------------ reading the view

    private static GameAction? Pass(PlayerView view)
        => view.LegalActions.FirstOrDefault(offer => offer.Action is PassPriorityAction)?.Action;

    /// <summary>The option ids of the rows that name these cards.</summary>
    private static List<string> Picks(DecisionView decision, IEnumerable<CardView> cards)
        => cards.Select(card => OptionId(decision)(card.Id)).Where(id => id is not null).Select(id => id!).ToList();

    private static Func<CardInstanceId, string?> OptionId(DecisionView decision)
        => id => decision.Options.FirstOrDefault(option => option.Card == id)?.Id;

    private static IEnumerable<CardView> Offered(PlayerView view, DecisionView decision)
        => decision.Options.Where(option => option.Enabled && option.Card is not null)
            .Select(option => view.AllKnownCards.FirstOrDefault(card => card.Id == option.Card))
            .Where(card => card is not null).Select(card => card!);

    private static List<CardView> Hand(PlayerView view)
        => view.Zones.Where(zone => zone.Zone.Kind == ZoneKind.Hand && zone.Zone.Owner == view.Viewer)
            .SelectMany(zone => zone.Cards)
            .Select(reference => view.AllKnownCards.FirstOrDefault(card => card.Id == reference.Id))
            .Where(card => card is not null).Select(card => card!).ToList();

    private static IEnumerable<CardView> Battlefield(PlayerView view, PlayerId owner)
        => view.Zones.Where(zone => zone.Zone.Kind == ZoneKind.Battlefield && zone.Zone.Owner == owner)
            .SelectMany(zone => zone.Cards)
            .Select(reference => view.AllKnownCards.FirstOrDefault(card => card.Id == reference.Id))
            .Where(card => card is not null).Select(card => card!);

    private static IEnumerable<CardView> Creatures(PlayerView view, bool mine)
        => view.Zones.Where(zone => zone.Zone.Kind == ZoneKind.Battlefield && zone.Zone.Owner is { } owner
                && (owner == view.Viewer) == mine)
            .SelectMany(zone => zone.Cards)
            .Select(reference => view.AllKnownCards.FirstOrDefault(card => card.Id == reference.Id))
            .Where(card => card is not null && IsType(card, "Creature")).Select(card => card!);

    private static PlayerViewEntry? Opponent(PlayerView view)
        => view.Players.Where(player => player.Id != view.Viewer && !player.HasLost).MinBy(player => player.Life);

    private static bool IsLand(CardView card) => IsType(card, "Land");

    private static bool IsType(CardView card, string type)
        => card.Types.Any(word => string.Equals(word, type, StringComparison.OrdinalIgnoreCase));

    private static int Value(CardView card) => card.Power + card.Toughness + ManaValue(card);

    /// <summary>The mana value of a printed cost like <c>{2}{R}{R}</c>.</summary>
    public static int ManaValue(CardView card) => ManaValue(card.PrintedManaCost ?? string.Empty);

    /// <summary>The mana value of a cost text.</summary>
    public static int ManaValue(string cost)
        => Symbols(cost).Sum(symbol => int.TryParse(symbol, NumberStyles.Integer, CultureInfo.InvariantCulture, out var generic)
            ? generic : symbol is "X" ? 0 : 1);

    private static IReadOnlyList<string> Symbols(string text)
        => Regex.Matches(text, @"\{([^}]+)\}").Select(match => match.Groups[1].Value.ToUpperInvariant()).ToList();

    private static readonly Regex DamagePattern = new(@"deals? (\d+) damage", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>The damage a burn text deals, or zero.</summary>
    public static int Damage(string text)
        => DamagePattern.Match(text) is { Success: true } match ? int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture) : 0;

    /// <summary>Whether an effect hurts what it targets.</summary>
    public static bool IsHarmful(string text)
    {
        var lower = text.ToLowerInvariant();
        return lower.Contains("damage") || lower.Contains("destroy") || lower.Contains("exile target")
            || Regex.IsMatch(lower, @"gets? -\d") || lower.Contains("return target") || lower.Contains("tap target")
            || lower.Contains("counter target") || lower.Contains("loses") || lower.Contains("discard");
    }

    private static bool IsHelpful(string text)
    {
        var lower = text.ToLowerInvariant();
        return Regex.IsMatch(lower, @"gets? \+\d") || lower.Contains("+1/+1") || lower.Contains("gain")
            || lower.Contains("untap target") || lower.Contains("enchant creature") || lower.Contains("equip");
    }

    private static bool Targets(string text) => text.Contains("target", StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether a burn text can hit a player.</summary>
    private static bool Reaches(string text)
        => text.Contains("any target", StringComparison.OrdinalIgnoreCase) || text.Contains("player", StringComparison.OrdinalIgnoreCase)
            || text.Contains("opponent", StringComparison.OrdinalIgnoreCase);

    private static Dictionary<string, int> ColourWeights(PlayerView view)
    {
        var weights = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var cards = Hand(view).Concat(Battlefield(view, view.Viewer));
        foreach (var symbol in cards.SelectMany(card => Symbols(card.PrintedManaCost ?? string.Empty)))
        {
            var colour = symbol switch { "W" => "White", "U" => "Blue", "B" => "Black", "R" => "Red", "G" => "Green", _ => null };
            if (colour is null) continue;
            weights[colour] = weights.TryGetValue(colour, out var seen) ? seen + 1 : 1;
        }

        return weights;
    }

    private static string? ColourOf(string label)
        => new[] { "White", "Blue", "Black", "Red", "Green" }.FirstOrDefault(colour => label.Contains(colour, StringComparison.OrdinalIgnoreCase));
}
