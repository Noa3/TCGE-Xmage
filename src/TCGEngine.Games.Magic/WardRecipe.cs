// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal sealed class WardRecipe(string name, string printing, string slot, string protectedColor)
{
    // Physical LEA #5, #8, #20, #33 and #44 have different legacy XMage slots.
    private static readonly WardRecipe[] Printings =
    [
        new("Black Ward", "black-ward|limited-edition-alpha", "189", "black"),
        new("Blue Ward", "blue-ward|limited-edition-alpha", "192", "blue"),
        new("Green Ward", "green-ward|limited-edition-alpha", "204", "green"),
        new("Red Ward", "red-ward|limited-edition-alpha", "217", "red"),
        new("White Ward", "white-ward|limited-edition-alpha", "228", "white"),
    ];
    internal string Name { get; } = name;
    internal string Printing { get; } = printing;
    internal string SpellId { get; } = printing + ":spell";
    internal string Keyword { get; } = MagicKeywords.ProtectionColors.From(protectedColor);
    private string ProtectedColor { get; } = protectedColor;
    private string Slot { get; } = slot;
    private const string Edition = "Limited Edition Alpha";
    private const string Cost = "{W}";
    private string Text { get; } = $"Enchant creature$Enchanted creature has protection from {protectedColor}. This effect doesn't remove {name}.";
    private static readonly MagicMana.ManaCost Price = new(0, [MagicColors.White]);

    internal static WardRecipe? Candidate(CardDefinition card) => Candidate(card.Name, card.SetCode);

    private static WardRecipe? Candidate(string name, string? edition) =>
        edition == Edition ? Array.Find(Printings, ward => ward.Name == name) : null;

    internal static WardRecipe? ForDefinition(CardDefinition card) =>
        Candidate(card) is { } ward && ward.Matches(card) ? ward : null;

    internal static WardRecipe? ForSpell(string? id) => Array.Find(Printings, ward => ward.SpellId == id);
    internal static WardRecipe? ForPrinting(string? id) => Array.Find(Printings, ward => ward.Printing == id);
    internal static bool IsHostPrompt(string prompt, Func<string, string> promptFor) =>
        Array.Exists(Printings, ward => prompt == promptFor(ward.Name));

    private bool Exact(string cardName, string id, string? edition, string? number) =>
        (cardName, id, edition, number) == (Name, Printing, Edition, Slot);

    internal static OracleInterpreter.Result? ReadOracle(XmageCard card)
    {
        if (Candidate(card.Name, card.SetName) is not { } ward || !ward.Exact(card.Name, card.Id, card.SetName, card.CollectorNumber))
            return null;
        return card.ManaCost == Cost && card.OracleText == ward.Text && card.Types is [MagicCardTypes.Enchantment, "Aura"]
            && card.Power.Length == 0 && card.Toughness.Length == 0 && card.Loyalty is null
            ? new([], [], []) : new([], [card.OracleText], []);
    }

    private bool Matches(CardDefinition card) => Exact(card.Name, card.Id, card.SetCode, card.CollectorNumber)
        && card.PrintedManaCost == Cost && card.ManaValue == 0 && card.ManaColors is ["White"]
        && card.OracleText == Text && card.RulesText == Text && card.Types is [MagicCardTypes.Enchantment, "Aura"]
        && card.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 } && card.Keywords.Count == 0 && card.Abilities.Count == 0;

    internal ActivatedAbility? ReadSpell(CardDefinition card) => Matches(card)
        ? new(SpellId, "Cast " + Name, [new MagicManaCost(Price)], [MagicTargets.Creature], [new AttachAuraEffect()], Text)
        : null;

    internal bool Accept(MagicCardPool pool, CardDefinition card) => Matches(card)
        && card.Costs is [MagicManaCost cost] && IsPrice(cost.Cost) && IsPrice(pool.GetManaCost(card))
        && pool.TargetsEntryOf(card.Id) is [var registered] && ReferenceEquals(registered, MagicTargets.Creature)
        && pool.GetTargetSpecs(card) is [var castTarget] && ReferenceEquals(castTarget, MagicTargets.Creature)
        && pool.SpellEntryOf(card.Id) is ActivatedAbility { Effects: [AttachAuraEffect],
            Costs: [MagicManaCost castingCost], Targets: [var target], IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0 }
            spell && spell.Id == SpellId && spell.Text == Text && IsPrice(castingCost.Cost) && ReferenceEquals(target, MagicTargets.Creature)
        && pool.GetAbilities(card).Count == 0 && MagicCardPool.StaticEffectsOf(card).Count == 0;

    private static bool IsPrice(MagicMana.ManaCost cost) => cost is { Value: 0, Colors: [MagicColors.White] };

    internal static bool GrantsProtection(MatchState state, CardInstanceId host, IReadOnlyList<string> sourceColors, CardInstanceId? except)
    {
        if (state.Cards.TryGet(host) is not { Zone.Kind: ZoneKind.Battlefield }) return false;
        foreach (var aura in state.Battlefields)
        {
            if (aura.Id == host || aura.Id == except || aura.IsFaceDown || aura.AttachedTo != host) continue;
            if (ForPrinting(aura.DefinitionId) is { } ward && sourceColors.Contains(ward.ProtectedColor, StringComparer.Ordinal)
                && ward.Matches(state.Cards.GetDefinition(aura.Id)))
                return MagicRules.HasCurrentType(state, host, MagicCardTypes.Creature); // HasLegalHost would recurse.
        }
        return false;
    }
}
