// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Globalization;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>"Whenever you cast a spell you don't own" / "... a spell they don't own": the cast card's owner is not its caster.</summary>
internal sealed class CastSpellNotOwnedCondition : IEventAwareCondition
{
    public bool IsMet(EffectContext context) => false;
    public bool IsMetFor(EffectContext context, IReadOnlyList<CardInstanceId> spells) =>
        spells is [var spell] && context.State.Cards.TryGet(spell) is { Zone.Kind: ZoneKind.Stack } card
        && card.Owner != card.Controller;
    public string Describe() => "the cast spell is not owned by its caster";
}

/// <summary>"Whenever a player casts a spell of the chosen color": the spell has the color chosen for the source permanent.</summary>
internal sealed class CastSpellChosenColorCondition : IEventAwareCondition
{
    public bool IsMet(EffectContext context) => false;
    public bool IsMetFor(EffectContext context, IReadOnlyList<CardInstanceId> spells) =>
        spells is [var spell] && context.State.Cards.TryGet(spell) is not null
        && AsEntersColorChoice.ChosenColor(context.State, context.Resolution.Source) is { } chosen
        && MagicRules.CurrentColorSymbols(context.State, spell).Any(symbol =>
            MagicKeywords.ProtectionColors.SymbolToName(symbol).Equals(chosen.ToString(), StringComparison.OrdinalIgnoreCase));
    public string Describe() => "a spell of the chosen color was cast";
}

/// <summary>"Whenever you cast a spell other than your first spell each turn" (and its your-turn wording).</summary>
internal sealed class CastSpellOtherThanFirstCondition(bool ownTurnOnly = false) : IEventAwareCondition
{
    internal bool OwnTurnOnly { get; } = ownTurnOnly;
    public bool IsMet(EffectContext context) => false;
    public bool IsMetFor(EffectContext context, IReadOnlyList<CardInstanceId> spells) =>
        spells is [var spell] && context.State.Cards.TryGet(spell) is { } card
        && SpellCastCounts.OfPlayer(context.State, card.Controller, false, context.State.TurnNumber) > 1
        && (!OwnTurnOnly || context.State.IsActivePlayer(card.Controller));
    public string Describe() => OwnTurnOnly ? "you cast a spell during your turn other than your first spell that turn" : "you cast a spell other than your first spell each turn";
}

/// <summary>"Whenever you cast a spell while &lt;this&gt; is attacking".</summary>
internal sealed class CastSpellSourceAttackingCondition(string subject) : IEventAwareCondition
{
    internal string Subject { get; } = subject;
    public bool IsMet(EffectContext context) => false;
    public bool IsMetFor(EffectContext context, IReadOnlyList<CardInstanceId> spells) =>
        spells is [var spell] && context.State.Cards.TryGet(spell) is { Zone.Kind: ZoneKind.Stack }
        && context.State.Cards.TryGet(context.Resolution.Source) is { Zone.Kind: ZoneKind.Battlefield, IsAttacking: true } source
        && IsSelf(context.State.Cards.GetDefinition(source.Id).Name, Subject);

    private static bool IsSelf(string name, string subject) =>
        subject == name || subject is "this creature" or "this permanent" or "~"
        || (name.Contains(',') && subject == name[..name.IndexOf(',')]);
    public string Describe() => "you cast a spell while this creature is attacking";
}

/// <summary>"Whenever you cast a spell with one or more targets".</summary>
internal sealed class CastSpellHasTargetsCondition : IEventAwareCondition
{
    public bool IsMet(EffectContext context) => false;
    public bool IsMetFor(EffectContext context, IReadOnlyList<CardInstanceId> spells)
    {
        if (spells is not [var spell] || context.State.Cards.TryGet(spell) is not { Zone.Kind: ZoneKind.Stack }) return false;
        var cast = context.State.Stack.LastOrDefault(entry => entry.Kind == StackItemKind.Spell && entry.SourceCard == spell);
        return cast is not null && (cast.Resolution.Targets.Count > 0 || cast.Resolution.StackTargets.Count > 0
            || cast.Resolution.PlayerTargets.Count > 0);
    }
    public string Describe() => "a spell with one or more targets was cast";
}

/// <summary>"Whenever you cast a spell that targets only this creature."</summary>
internal sealed class CastSpellTargetsOnlySourceCondition : IEventAwareCondition
{
    public bool IsMet(EffectContext context) => false;
    public bool IsMetFor(EffectContext context, IReadOnlyList<CardInstanceId> spells)
    {
        if (spells is not [var spell] || context.State.Cards.TryGet(spell) is not { Zone.Kind: ZoneKind.Stack }) return false;
        var cast = context.State.Stack.LastOrDefault(entry => entry.Kind == StackItemKind.Spell && entry.SourceCard == spell);
        return cast is not null && cast.Resolution.StackTargets.Count == 0 && cast.Resolution.PlayerTargets.Count == 0
            && cast.Resolution.Targets is [var target] && target == context.Resolution.Source;
    }
    public string Describe() => "a spell that targets only this permanent was cast";
}

/// <summary>"Whenever you cast a spell that targets only a single &lt;permanent&gt;."</summary>
internal sealed class CastSpellTargetsOnlySubjectCondition(string subject) : IEventAwareCondition
{
    internal string Subject { get; } = subject;
    public bool IsMet(EffectContext context) => false;
    public bool IsMetFor(EffectContext context, IReadOnlyList<CardInstanceId> spells)
    {
        if (spells is not [var spell] || context.State.Cards.TryGet(spell) is not { Zone.Kind: ZoneKind.Stack }) return false;
        var cast = context.State.Stack.LastOrDefault(entry => entry.Kind == StackItemKind.Spell && entry.SourceCard == spell);
        if (cast is null || cast.Resolution.StackTargets.Count != 0 || cast.Resolution.PlayerTargets.Count != 0
            || cast.Resolution.Targets is not [var target]) return false;
        if (context.State.Cards.TryGet(context.Resolution.Source) is { } source)
        {
            var name = context.State.Cards.GetDefinition(source.Id).Name;
            if (Subject == name || (name.StartsWith(Subject + ",", StringComparison.Ordinal) && Subject.Trim().Length > 0))
                return target == source.Id;
        }
        return context.State.Cards.TryGet(target) is { } card
            && PermanentSubject.Read(Subject) is { } test && test(context.State, card, context.Controller);
    }
    public string Describe() => $"a spell that targets only a {Subject} was cast";
}

/// <summary>"When you cast your commander": the cast card is the controller's designated commander.</summary>
internal sealed class CastSpellCommanderCondition : IEventAwareCondition
{
    public bool IsMet(EffectContext context) => false;
    public bool IsMetFor(EffectContext context, IReadOnlyList<CardInstanceId> spells) =>
        spells is [var spell] && context.State.Cards.TryGet(spell) is { Zone.Kind: ZoneKind.Stack }
        && CommanderManaIdentity.IsCommanderCard(context.State, context.Controller, spell.Value);
    public string Describe() => "you cast your commander";
}

/// <summary>"... a spell that has the same name as a card in the caster's graveyard".</summary>
internal sealed class CastSpellNameInCasterGraveyardCondition : IEventAwareCondition
{
    public bool IsMet(EffectContext context) => false;
    public bool IsMetFor(EffectContext context, IReadOnlyList<CardInstanceId> spells)
    {
        if (spells is not [var spell] || context.State.Cards.TryGet(spell) is not { } card) return false;
        var name = context.State.Cards.GetDefinition(spell).Name;
        return context.State.Zone(ZoneId.Of(ZoneKind.Graveyard, card.Controller)).Order
            .Any(id => id != spell && context.State.Cards.TryGet(id) is { } other
                && context.State.Cards.GetDefinition(other.Id).Name.Equals(name, StringComparison.Ordinal));
    }
    public string Describe() => "a spell with the same name as a card in the caster's graveyard was cast";
}

/// <summary>"Whenever an opponent casts a spell that targets you or a creature you control".</summary>
internal sealed class CastSpellTargetsMeOrMyCreatureCondition : IEventAwareCondition
{
    public bool IsMet(EffectContext context) => false;
    public bool IsMetFor(EffectContext context, IReadOnlyList<CardInstanceId> spells)
    {
        if (spells is not [var spell] || context.State.Cards.TryGet(spell) is not { Zone.Kind: ZoneKind.Stack }) return false;
        var cast = context.State.Stack.LastOrDefault(entry => entry.Kind == StackItemKind.Spell && entry.SourceCard == spell);
        if (cast is null) return false;
        if (cast.Resolution.PlayerTargets.Contains(context.Controller)) return true;
        return PermanentSubject.Read("creature you control") is { } test
            && cast.Resolution.Targets.Any(target => context.State.Cards.TryGet(target) is { } card
                && card.Controller == context.Controller && test(context.State, card, context.Controller));
    }
    public string Describe() => "a spell targets you or a creature you control";
}

/// <summary>"Whenever you cast an instant spell during your main phase".</summary>
internal sealed class CastSpellDuringMainPhaseCondition : IEventAwareCondition
{
    public bool IsMet(EffectContext context) => false;
    public bool IsMetFor(EffectContext context, IReadOnlyList<CardInstanceId> spells) =>
        spells is [var spell] && context.State.Cards.TryGet(spell) is { } card
        && context.State.IsActivePlayer(card.Controller)
        && context.State.Phase is nameof(MagicPhase.PrecombatMain) or nameof(MagicPhase.PostcombatMain);
    public string Describe() => "it is your main phase";
}
