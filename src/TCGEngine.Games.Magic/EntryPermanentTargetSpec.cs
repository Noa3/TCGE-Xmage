// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Current battlefield domains shared by the bounded targeted entry programs.</summary>
internal sealed class EntryPermanentTargetSpec(string subject, string? controlledSubtype = null, bool withoutFlying = false, bool another = false,
    bool upToOne = false, bool thatPlayer = false)
    : ITargetSpec
{
    internal string Subject { get; } = subject;
    /// <summary>
    /// "target creature that player controls": the trigger's event player (the damaged player, the caster) must control it.
    /// Checked where the target is chosen (MagicRules.EntryTargetCandidates), from the waiting trigger's EventController.
    /// </summary>
    internal bool ThatPlayer { get; } = thatPlayer;
    internal EntryPermanentTargetSpec AsThatPlayer() => new(Subject, controlledSubtype, withoutFlying, Another, UpToOne, thatPlayer: true);
    /// <summary>"another target ...": the ability's own source is excluded where the target is chosen.</summary>
    internal bool Another { get; } = another;
    /// <summary>"up to one target ...": the controller may also choose no target (CR 115.1, 601.2c).</summary>
    internal bool UpToOne { get; } = upToOne;
    /// <summary>"... another target creature with the same controller": the slot must be controlled by whoever controls the first target.</summary>
    internal bool SameControllerAsFirst { get; init; }
    internal EntryPermanentTargetSpec AsSameController() => new(Subject, controlledSubtype, withoutFlying, Another, UpToOne, ThatPlayer) { SameControllerAsFirst = true };
    internal EntryPermanentTargetSpec AsAnother() => new(Subject, controlledSubtype, withoutFlying, another: true, UpToOne, ThatPlayer);
    internal EntryPermanentTargetSpec AsUpToOne() => new(Subject, controlledSubtype, withoutFlying, Another, upToOne: true, ThatPlayer);
    internal bool IsUnqualified => controlledSubtype is null && !withoutFlying;
    internal bool IsLegalTarget(MatchState state, CardInstanceId id, PlayerId chooser,
        IEnumerable<IReadOnlyList<PlayerId>>? teams = null)
    {
        if (state.Cards.TryGet(id) is not { Zone.Kind: ZoneKind.Battlefield } card) return false;
        if (controlledSubtype is not null) return card.Controller == chooser
            && CountSubtypePermanents.MatchesSubtype(card, state.Cards.GetDefinition(id), controlledSubtype, state);
        if (withoutFlying) return card.Controller == chooser && MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature)
            && !MagicRules.HasBlockingKeyword(state, card, MagicKeywords.Flying);
        var body = Subject;
        const string opponent = " an opponent controls";
        if (body.EndsWith(opponent, StringComparison.Ordinal))
        {
            if (!state.OpponentsOf(chooser, teams).Any(player => player.Id == card.Controller && !player.HasLost)) return false;
            body = body[..^opponent.Length];
        }
        return body switch
        {
            "permanent" => true,
            "artifact" => MagicRules.HasCurrentType(state, id, MagicCardTypes.Artifact),
            "enchantment" => MagicRules.HasCurrentType(state, id, MagicCardTypes.Enchantment),
            "artifact or enchantment" => MagicRules.HasCurrentType(state, id, MagicCardTypes.Artifact)
                || MagicRules.HasCurrentType(state, id, MagicCardTypes.Enchantment),
            "creature or enchantment" => MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature)
                || MagicRules.HasCurrentType(state, id, MagicCardTypes.Enchantment),
            AcidicSlimePrintings.Subject => MagicRules.HasCurrentType(state, id, MagicCardTypes.Artifact)
                || MagicRules.HasCurrentType(state, id, MagicCardTypes.Enchantment)
                || MagicRules.HasCurrentType(state, id, MagicCardTypes.Land),
            "land" => MagicRules.HasCurrentType(state, id, MagicCardTypes.Land),
            "creature" => MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature),
            NekrataalPrintings.Subject => MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature)
                && !MagicRules.HasCurrentType(state, id, MagicCardTypes.Artifact)
                && !MagicRules.HasCurrentColor(state, id, "black"),
            "creature you control" => card.Controller == chooser && MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature),
            "creature you own" => card.Owner == chooser && MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature),
            "artifact or creature you control" => card.Controller == chooser
                && (MagicRules.HasCurrentType(state, id, MagicCardTypes.Artifact) || MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature)),
            "enchantment creature" => MagicRules.HasCurrentType(state, id, MagicCardTypes.Enchantment)
                && MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature),
            "tapped creature" => card.IsTapped && MagicRules.HasCurrentType(state, id, MagicCardTypes.Creature),
            "nonland permanent" => !MagicRules.HasCurrentType(state, id, MagicCardTypes.Land),
            // Any other printed description the generic subject reader understands completely.
            _ => PermanentSubject.Read(Subject) is { } test && test(state, card, chooser),
        };
    }
    public IReadOnlyList<CardInstanceId> GetLegalTargets(MatchState state, PlayerId chooser) => GetLegalTargets(state, chooser, null);
    internal IReadOnlyList<CardInstanceId> GetLegalTargets(MatchState state, PlayerId chooser, IEnumerable<IReadOnlyList<PlayerId>>? teams) =>
        state.Battlefields.Where(card => IsLegalTarget(state, card.Id, chooser, teams)).Select(card => card.Id).ToArray();
    public string Describe() => (UpToOne ? "up to one " : "") + (Another ? "another target " : "target ") + Subject
        + (ThatPlayer ? " that player controls" : "");
}
