// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class ElementalBlastRecipe
{
    private static readonly IReadOnlyDictionary<(string Name, string Edition), Printing> Printings = BuildPrintings();
    private static readonly IReadOnlyDictionary<string, Printing> ByCardId =
        Printings.Values.ToDictionary(printing => printing.Id, StringComparer.Ordinal);

    private static IReadOnlyDictionary<(string, string), Printing> BuildPrintings()
    {
        var printings = new Dictionary<(string, string), Printing>();
        Add("Blue Elemental Blast", "{U}", MagicColors.Blue, "red",
            ("Limited Edition Alpha", "50", "C"), ("Limited Edition Beta", "50", "C"), ("Unlimited Edition", "50", "C"),
            ("Revised Edition", "49", "C"), ("Fourth Edition", "63", "C"), ("Masters Edition IV", "39", "U"),
            ("Media Inserts", "5", "Special"));
        Add("Red Elemental Blast", "{R}", MagicColors.Red, "blue",
            ("Limited Edition Alpha", "170", "C"), ("Limited Edition Beta", "171", "C"), ("Unlimited Edition", "170", "C"),
            ("Revised Edition", "170", "C"), ("Fourth Edition", "236", "C"), ("Masters Edition IV", "131", "U"));
        return printings;

        void Add(string name, string mana, MagicColors color, string targetColor,
            params (string Edition, string Slot, string Rarity)[] slots)
        {
            var slug = XmageCard.Slug(name);
            var text = $"Choose one - Counter target {targetColor} spell; or destroy target {targetColor} permanent.";
            foreach (var (edition, slot, rarity) in slots)
                printings.Add((name, edition), new(name, slug, edition, slot, rarity, mana, color, targetColor, text));
        }
    }

    internal sealed record Mode(string Choice, string Label, ActivatedAbility Ability)
    {
        internal string StackDescription => $"Cast {Ability.Name}: {Label}";

        internal bool HasTargetShape(IReadOnlyList<CardInstanceId>? cards, IReadOnlyList<StackItemId>? stack) =>
            Ability.Targets[0] is StackTargetSpec
                ? cards is { Count: 0 } && stack is [{ Value: > 0 }]
                : cards is [{ Value: > 0 }] && stack is { Count: 0 };
    }

    internal sealed class Printing
    {
        private readonly string _slot;
        private readonly string _rarity;
        private readonly string _mana;
        private readonly MagicColors _color;
        private readonly AnnounceMode _announcement;

        internal Printing(string name, string slug, string edition, string slot, string rarity, string mana,
            MagicColors color, string targetColor, string text)
        {
            Name = name;
            Id = slug + "|" + XmageCard.Slug(edition);
            Text = text;
            _slot = slot;
            _rarity = rarity;
            _mana = mana;
            _color = color;
            _announcement = new(slug + ":choose-one", name, text);
            Modes = Array.AsReadOnly(new[]
            {
                CreateMode("counter", $"Counter target {targetColor} spell.",
                    new StackTargetSpec($"target {targetColor} spell", (state, entry) =>
                        // A copy of a spell is a spell too (CR 707.10), and a Fork copy is red whatever it copies.
                        entry.Kind == StackItemKind.Spell && MagicRules.StackSpellHasColor(state, entry, targetColor)), new CounterTargetSpellEffect()),
                CreateMode("destroy", $"Destroy target {targetColor} permanent.",
                    new TargetSpec($"target {targetColor} permanent", (state, id) =>
                        state.Cards.TryGet(id) is { Zone.Kind: ZoneKind.Battlefield }
                        && MagicRules.HasCurrentColor(state, id, targetColor)), new DestroyEffect()),
            });
        }

        internal string Name { get; }
        internal string Id { get; }
        internal string SpellId => Id + ":spell";
        internal string Text { get; }
        internal IReadOnlyList<Mode> Modes { get; }
        private MagicMana.ManaCost Price => new(0, [_color]);

        private Mode CreateMode(string choice, string label, ITargetSpec target, IEffect effect) =>
            new(choice, label, new(SpellId + ":" + choice, Name, [new MagicManaCost(Price)], [target], [effect], Text));

        internal Mode? Select(IReadOnlyList<string>? choices) => choices is [var choice]
            ? Modes.FirstOrDefault(mode => mode.Choice == choice) : null;

        internal Mode? ModeOf(string? abilityId) => Modes.FirstOrDefault(mode => mode.Ability.Id == abilityId);

        internal bool Matches(string id, string? slot, string? rarity, string? mana, string text, IReadOnlyList<string> types) =>
            (id, slot, rarity, mana, text) == (Id, _slot, _rarity, _mana, Text) && types is [MagicCardTypes.Instant];

        private bool Matches(CardDefinition card) =>
            ReferenceEquals(Candidate(card), this)
            && Matches(card.Id, card.CollectorNumber, card.Rarity, card.PrintedManaCost, card.OracleText, card.Types)
            && card.RulesText == Text && card.ManaValue == 0 && card.ManaColors is [var color] && color == _color.ToString()
            && card.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 } && card.Keywords.Count == 0 && card.Abilities.Count == 0;

        internal ActivatedAbility? ReadSpell(CardDefinition card) => Matches(card)
            ? new(SpellId, Name, [new MagicManaCost(Price)], [], [_announcement], Text) : null;

        internal bool Accept(MagicCardPool pool, CardDefinition card) => Matches(card)
            && pool.SpellEntryOf(card.Id) is ActivatedAbility
            {
                IsManaAbility: false, CanActivateOnSelf: true, Activation.Count: 0, Targets.Count: 0, Effects: [var effect],
                Costs: [MagicManaCost cost],
            } spell && spell.Id == SpellId && spell.Text == Text && ReferenceEquals(effect, _announcement)
            && MatchesPrice(cost.Cost) && MatchesPrice(pool.GetManaCost(card))
            && pool.GetTargetSpecs(card).Count == 0 && pool.TargetsEntryOf(card.Id).Count == 0
            && pool.GetAbilities(card).Count == 0 && MagicCardPool.StaticEffectsOf(card).Count == 0;

        private bool MatchesPrice(MagicMana.ManaCost cost) => cost.Value == 0 && cost.Colors is [var color] && color == _color;
    }

    internal static Printing? Candidate(string name, string? edition) =>
        edition is not null ? Printings.GetValueOrDefault((name, edition)) : null;

    internal static Printing? Candidate(CardDefinition card) => Candidate(card.Name, card.SetCode);

    internal static Printing? ForCardId(string? id) => id is not null ? ByCardId.GetValueOrDefault(id) : null;

    internal static Printing? ForAbilityId(string? id) =>
        id is not null && id.IndexOf(':') is > 0 and var split && ForCardId(id[..split]) is { } printing
        && (id == printing.SpellId || printing.ModeOf(id) is not null) ? printing : null;

    internal static OracleInterpreter.Result ReadOracle(XmageCard card, Printing printing) =>
        printing.Matches(card.Id, card.CollectorNumber, card.Rarity, card.ManaCost, card.OracleText, card.Types)
        && card.ManaValue == 0 && card.Power.Length == 0 && card.Toughness.Length == 0 && card.Loyalty is null
            ? new([], [], []) : new([], [card.OracleText], []);

    internal static ActivatedAbility? FindMode(MagicCardPool pool, string id, string text) =>
        ForAbilityId(id) is { } printing && printing.ModeOf(id) is { } mode && text == printing.Text
        && pool.Find(printing.Id) is { } card && printing.Accept(pool, card) ? mode.Ability : null;

    // The catalogue represents the whole spell. Only a selected, target-bearing mode is stacked.
    private sealed class AnnounceMode(string id, string name, string text) : EffectComponent
    {
        public override string Id => id;
        public override string Describe() => text;
        public override void Resolve(EffectContext context) =>
            throw new InvalidOperationException($"{name} must announce a mode before payment.");
    }
}
