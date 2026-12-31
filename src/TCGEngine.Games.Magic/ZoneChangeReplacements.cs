// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>
/// Static one-shot zone-change replacements printed on permanents: death replacements ("If ~ would die, ..."),
/// opponent-creature death exile, damaged-by-source death exile, and graveyard-arrival exiles. They are read from
/// the matching permanent's printed lines when a move would put a card into a graveyard.
/// </summary>
internal static partial class ZoneChangeReplacements
{
    internal const string LibraryTopTag = "magic.replacement.library-top";
    internal const string ShuffleTag = "magic.replacement.shuffle";

    private enum SelfDeath { None, Exile, LibraryTop, LibraryBottom, LibraryShuffle }
    private enum DamageWatcher { None, Self, EnchantedCreature }

    private sealed record Program(
        SelfDeath Self = SelfDeath.None,
        bool OpponentCreatureDeath = false,
        DamageWatcher DamageWatcher = DamageWatcher.None,
        bool CardOrTokenGraveyardExile = false,
        bool InstantOrSorceryGraveyardExile = false,
        bool PermanentGraveyardExile = false,
        bool OpponentGraveyardCardExile = false,
        bool OpponentGraveyardCreatureCardExile = false)
    {
        internal bool Any => Self != SelfDeath.None || OpponentCreatureDeath || DamageWatcher != DamageWatcher.None
            || CardOrTokenGraveyardExile || InstantOrSorceryGraveyardExile || PermanentGraveyardExile
            || OpponentGraveyardCardExile || OpponentGraveyardCreatureCardExile;
    }

    private static readonly Program Empty = new();
    private static readonly ConditionalWeakTable<CardDefinition, Holder> Cache = new();
    private sealed class Holder { internal Program Program = Empty; }

    [GeneratedRegex(@"\AIf (?<who>.+?) would die, put (?<it>.+?) on the bottom of its owner's library instead\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex SelfBottomLine();
    [GeneratedRegex(@"\AIf (?<who>.+?) would die, put (?<it>.+?) on top of its owner's library instead\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex SelfTopLine();
    [GeneratedRegex(@"\AIf (?<who>.+?) would die, shuffle it into your library instead\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex SelfShuffleLine();
    [GeneratedRegex(@"\AIf (?<who>.+?) would die, exile it instead\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex SelfExileLine();
    [GeneratedRegex(@"\AIf a creature dealt damage by (?<who>.+?) this turn would die, exile it instead\.\z", RegexOptions.CultureInvariant)]
    private static partial Regex DamagedDeathExileLine();

    private const string OpponentCreatureDeathLine = "If a creature an opponent controls would die, exile it instead.";
    private const string CardOrTokenGraveyardLine = "If a card or token would be put into a graveyard from anywhere, exile it instead.";
    private const string InstantOrSorceryGraveyardLine = "If an instant or sorcery card would be put into a graveyard from anywhere, exile it instead.";
    private const string PermanentGraveyardLine = "If a permanent would be put into a graveyard, exile it instead.";
    private const string OpponentGraveyardCardLine = "If a card would be put into an opponent's graveyard from anywhere, exile it instead.";
    private const string OpponentGraveyardCreatureCardLine = "If a creature card would be put into an opponent's graveyard from anywhere, exile it instead.";

    private static bool IsSelfName(string name, string who) =>
        who == name || who is "this creature" or "this permanent" or "this card"
        || name.Contains(',') && who == name[..name.IndexOf(',')];

    private static SelfDeath SelfDeathOf(string line, string name)
    {
        if (SelfExileLine().Match(line) is { Success: true } exile && IsSelfName(name, exile.Groups["who"].Value))
            return SelfDeath.Exile;
        if (SelfBottomLine().Match(line) is { Success: true } bottom && IsSelfName(name, bottom.Groups["who"].Value)
            && (bottom.Groups["it"].Value is "it" || IsSelfName(name, bottom.Groups["it"].Value)))
            return SelfDeath.LibraryBottom;
        if (SelfTopLine().Match(line) is { Success: true } top && IsSelfName(name, top.Groups["who"].Value)
            && (top.Groups["it"].Value is "it" || IsSelfName(name, top.Groups["it"].Value)))
            return SelfDeath.LibraryTop;
        if (SelfShuffleLine().Match(line) is { Success: true } shuffle && IsSelfName(name, shuffle.Groups["who"].Value))
            return SelfDeath.LibraryShuffle;
        return SelfDeath.None;
    }

    private static DamageWatcher DamageWatcherOf(string line, string name, IReadOnlyList<string> types)
    {
        if (DamagedDeathExileLine().Match(line) is not { Success: true } damaged) return DamageWatcher.None;
        var who = damaged.Groups["who"].Value;
        if (who == "enchanted creature" && AuraAttachment.IsAura(types)) return DamageWatcher.EnchantedCreature;
        return IsSelfName(name, who) ? DamageWatcher.Self : DamageWatcher.None;
    }

    private static Program Parse(CardDefinition definition)
    {
        var text = definition.OracleText;
        if (!text.Contains("would die", StringComparison.Ordinal) && !text.Contains("would be put into a graveyard", StringComparison.Ordinal)
            && !text.Contains("would be put into an opponent's graveyard", StringComparison.Ordinal))
            return Empty;
        var program = Empty;
        foreach (var raw in text.Split('$'))
        {
            var line = raw.Trim();
            if (line.Length == 0) continue;
            var self = SelfDeathOf(line, definition.Name);
            var watcher = DamageWatcherOf(line, definition.Name, definition.Types);
            program = program with
            {
                Self = self != SelfDeath.None ? self : program.Self,
                OpponentCreatureDeath = program.OpponentCreatureDeath || line == OpponentCreatureDeathLine,
                DamageWatcher = watcher != DamageWatcher.None ? watcher : program.DamageWatcher,
                CardOrTokenGraveyardExile = program.CardOrTokenGraveyardExile || line == CardOrTokenGraveyardLine,
                InstantOrSorceryGraveyardExile = program.InstantOrSorceryGraveyardExile || line == InstantOrSorceryGraveyardLine,
                PermanentGraveyardExile = program.PermanentGraveyardExile || line == PermanentGraveyardLine,
                OpponentGraveyardCardExile = program.OpponentGraveyardCardExile || line == OpponentGraveyardCardLine,
                OpponentGraveyardCreatureCardExile = program.OpponentGraveyardCreatureCardExile || line == OpponentGraveyardCreatureCardLine,
            };
        }
        return program;
    }

    private static Program ProgramOf(CardDefinition definition) =>
        Cache.GetValue(definition, static d => new Holder { Program = Parse(d) }).Program;

    internal static bool IsProgramLine(string line, string name, IReadOnlyList<string> types)
    {
        var text = line.Trim();
        return SelfDeathOf(text, name) != SelfDeath.None || DamageWatcherOf(text, name, types) != DamageWatcher.None
            || IsDeathTokenLine(text) || text is OpponentCreatureDeathLine or CardOrTokenGraveyardLine or InstantOrSorceryGraveyardLine or PermanentGraveyardLine
                or OpponentGraveyardCardLine or OpponentGraveyardCreatureCardLine;
    }

    internal static bool Has(CardDefinition definition) => ProgramOf(definition).Any || DeathTokenOf(definition) is not null;

    private static bool IsOpponent(MatchState state, PlayerId a, PlayerId b) =>
        state.OpponentsOf(a).Any(player => player.Id == b);

    private static ZoneId Exile(CardInstance card) => ZoneId.Of(ZoneKind.Exile, card.Owner);
    private static ZoneId Library(CardInstance card) => ZoneId.Of(ZoneKind.Library, card.Owner);

    private static bool DamagedByWatcher(MatchState state, CardInstance card)
    {
        if (!card.TurnBound.Any(effect => effect.Kind == DamagedDeathTriggers.Marker)) return false;
        var sources = DamagedDeathTriggers.SourcesOf(state, card);
        if (sources.Length == 0) return false;
        foreach (var permanent in state.Battlefields)
        {
            if (permanent.IsFaceDown || permanent.PhasedOut) continue;
            var definition = state.Cards.GetDefinition(permanent.Id);
            var watcher = ProgramOf(definition).DamageWatcher;
            if (watcher == DamageWatcher.None) continue;
            if (watcher == DamageWatcher.Self && sources.Contains(permanent.Id)) return true;
            if (watcher == DamageWatcher.EnchantedCreature && permanent.AttachedTo is { } host
                && sources.Contains(host) && AuraAttachment.HasLegalHost(state, permanent)) return true;
        }
        return false;
    }

    internal static bool HasDamageSourceWatcher(MatchState state, CardInstanceId source)
    {
        if (state.Cards.TryGet(source) is not { IsFaceDown: false } from) return false;
        if (from.Zone.Kind == ZoneKind.Battlefield && ProgramOf(state.Cards.GetDefinition(source)).DamageWatcher == DamageWatcher.Self)
            return true;
        foreach (var permanent in state.Battlefields)
        {
            if (permanent.IsFaceDown || permanent.PhasedOut) continue;
            // An enchanted-creature watcher may attach to this source after the damage was dealt; the damage
            // history must exist for it to read when the damaged creature later dies this turn.
            if (ProgramOf(state.Cards.GetDefinition(permanent.Id)).DamageWatcher == DamageWatcher.EnchantedCreature) return true;
        }
        return false;
    }

    internal static ZoneId Replace(MatchState state, CardInstanceId cardId, ZoneId from, ZoneId to)
    {
        if (to.Kind != ZoneKind.Graveyard || state.Cards.TryGet(cardId) is not { } card) return to;
        var cardDefinition = state.Cards.GetDefinition(cardId);
        var fromBattlefield = from.Kind == ZoneKind.Battlefield;
        var isCreature = fromBattlefield && MagicRules.HasCurrentType(state, cardId, MagicCardTypes.Creature);
        var selfProgram = ProgramOf(cardDefinition);
        if (fromBattlefield && isCreature)
        {
            switch (selfProgram.Self)
            {
                case SelfDeath.Exile: return Exile(card);
                case SelfDeath.LibraryTop:
                    card.Tags.Add(LibraryTopTag);
                    return Library(card);
                case SelfDeath.LibraryBottom:
                    return Library(card);
                case SelfDeath.LibraryShuffle:
                    card.Tags.Add(ShuffleTag);
                    return Library(card);
            }
        }

        foreach (var permanent in state.Battlefields)
        {
            if (permanent.IsFaceDown || permanent.PhasedOut) continue;
            var definition = state.Cards.GetDefinition(permanent.Id);
            var program = ProgramOf(definition);
            if (fromBattlefield && isCreature && ReplacesOpponentDeathWithToken(state, permanent, definition, card)) return Exile(card);
            if (!program.Any) continue;
            // "a card or token would be put into a graveyard from anywhere": every destination card, token included.
            if (program.CardOrTokenGraveyardExile) return Exile(card);
            // "a card would be put into an opponent's graveyard from anywhere" (Leyline of the Void).
            if (program.OpponentGraveyardCardExile && !card.IsToken && to.Owner is { } owner && IsOpponent(state, permanent.Controller, owner))
                return Exile(card);
            // "an instant or sorcery card would be put into a graveyard from anywhere" (Dryad Militant).
            if (program.InstantOrSorceryGraveyardExile && !card.IsToken
                && (cardDefinition.HasType(MagicCardTypes.Instant) || cardDefinition.HasType(MagicCardTypes.Sorcery)))
                return Exile(card);
            // "a permanent would be put into a graveyard" (Samurai of the Pale Curtain).
            if (program.PermanentGraveyardExile && fromBattlefield) return Exile(card);
            // "a creature card would be put into an opponent's graveyard from anywhere" (Anafenza, the Foremost).
            if (program.OpponentGraveyardCreatureCardExile && !card.IsToken && cardDefinition.HasType(MagicCardTypes.Creature)
                && to.Owner is { } graveOwner && IsOpponent(state, permanent.Controller, graveOwner))
                return Exile(card);
            if (!fromBattlefield || !isCreature) continue;
            // "If a creature an opponent controls would die, exile it instead." (Misery's Shadow, Stone of Erech).
            if (program.OpponentCreatureDeath && IsOpponent(state, permanent.Controller, card.Controller))
                return Exile(card);
            // "If a creature dealt damage by ~ / enchanted creature this turn would die, exile it instead."
            if (program.DamageWatcher != DamageWatcher.None && DamagedByWatcher(state, card))
                return Exile(card);
        }
        return to;
    }

    internal static void HandleLibraryArrival(MatchState state, CardInstanceId card, ZoneId to, IEffectRuntime runtime)
    {
        if (to.Kind != ZoneKind.Library || state.Cards.TryGet(card) is not { } moved) return;
        if (moved.Tags.Remove(LibraryTopTag))
        {
            var library = state.Zone(to);
            if (library.Remove(card)) library.InsertAtTop(card);
        }
        if (moved.Tags.Remove(ShuffleTag))
        {
            runtime.Log($"{state.Cards.GetDefinition(card).Name} is shuffled into its owner's library instead.");
            runtime.ShuffleLibraryExcept(moved.Owner, []);
        }
    }
}
