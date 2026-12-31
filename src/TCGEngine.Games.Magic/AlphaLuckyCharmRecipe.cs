// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

internal static class AlphaLuckyCharmRecipe
{
    private const string PrintedCost = "{1}";
    private const string TriggerSuffix = ":color-cast-life";
    private static readonly MagicMana.ManaCost Price = new(1, []);

    private sealed record Printing(string Name, string Edition, string Number, string Color)
    {
        public string Id { get; } = XmageCard.Slug(Name) + "|" + XmageCard.Slug(Edition);
        public string Text => $"Whenever a player casts a {Color} spell, you may pay {{1}}. If you do, you gain 1 life.";
        public string TriggerId => Id + TriggerSuffix;
        public string SpellId => Id + ":spell";

        public bool Matches(string id, string name, string? edition, string? number, string rarity, string? cost,
            IReadOnlyList<string> types, string text) =>
            (id, name, edition, number, rarity, cost, text) == (Id, Name, Edition, Number, "U", PrintedCost, Text)
            && types is [MagicCardTypes.Artifact];
    }

    private static readonly IReadOnlyDictionary<(string Name, string Edition), Printing> Printings = BuildPrintings();
    private static readonly IReadOnlyDictionary<string, Printing> Triggers =
        Printings.Values.ToDictionary(printing => printing.TriggerId, StringComparer.Ordinal);

    private static Dictionary<(string, string), Printing> BuildPrintings()
    {
        var result = new Dictionary<(string, string), Printing>();
        void Add(string name, string edition, string slot, string color) => result.Add((name, edition), new(name, edition, slot, color));
        void AddEdition(string edition, string crystalRod, string ironStar, string ivoryCup, string throneOfBone, string woodenSphere)
        {
            Add("Crystal Rod", edition, crystalRod, "blue");
            Add("Iron Star", edition, ironStar, "red");
            Add("Ivory Cup", edition, ivoryCup, "white");
            Add("Throne of Bone", edition, throneOfBone, "black");
            Add("Wooden Sphere", edition, woodenSphere, "green");
        }

        AddEdition("Limited Edition Alpha", "239", "250", "251", "273", "276");
        AddEdition("Limited Edition Beta", "241", "252", "253", "275", "278");
        AddEdition("Unlimited Edition", "240", "251", "252", "274", "277");
        AddEdition("Revised Edition", "242", "252", "253", "279", "281");
        AddEdition("Fourth Edition", "329", "344", "345", "371", "377");
        AddEdition("Fifth Edition", "361", "379", "380", "403", "409");
        AddEdition("Classic Sixth Edition", "277", "291", "292", "316", "318");
        AddEdition("Seventh Edition", "291", "301", "302", "322", "324");
        AddEdition("Eighth Edition", "295", "304", "305", "317", "321");
        return result;
    }

    internal static bool IsCandidate(string name, string? edition) => edition is not null && Printings.ContainsKey((name, edition));

    private static Printing? ExactPrinting(CardDefinition card) => card.SetCode is { } edition
        && Printings.TryGetValue((card.Name, edition), out var printing)
        && printing.Matches(card.Id, card.Name, edition, card.CollectorNumber, card.Rarity, card.PrintedManaCost, card.Types, card.OracleText)
        && card.RulesText == printing.Text && card.ManaValue == 1 && card.ManaColors.Count == 0 && card.Keywords.Count == 0
        && card.Stats is { Power: 0, Toughness: 0, Extra.Count: 0 } ? printing : null;

    internal static OracleInterpreter.Result Read(XmageCard card)
    {
        return Printings.TryGetValue((card.Name, card.SetName), out var printing)
            && printing.Matches(card.Id, card.Name, card.SetName, card.CollectorNumber, card.Rarity, card.ManaCost, card.Types, card.OracleText)
            && card.Power == "" && card.Toughness == "" && card.Loyalty is null
            ? new([new TriggeredAbility(printing.TriggerId, printing.Name, TriggerType.OnSpellCast, [],
                [], [new UnlessPaymentEffect(
                    new UnlessPaymentCondition(PaymentPayer.ThatPlayer, new StaticValue(1)),
                    new CompositeEffect(), new ChangeLifeEffect(1))], printing.Text, [new CastColor(printing.Color)])], [], [])
            : new([], [card.OracleText], []);
    }

    internal static ActivatedAbility? ReadSpell(CardDefinition card) => ExactPrinting(card) is { } printing
        ? new(printing.SpellId, printing.Name, [new MagicManaCost(Price)], [], [], printing.Text)
        : null;

    private static bool Supports(Printing printing, ICardAbility ability) => ability is TriggeredAbility
    {
        Trigger: TriggerType.OnSpellCast, Step: "", NeedsOnBattlefield: true, Targets.Count: 0, Costs.Count: 0,
        Conditions: [CastColor color], Effects: [UnlessPaymentEffect {
            Condition: { Payer: PaymentPayer.ThatPlayer, Amount: StaticValue { Value: 1 } }, FixedCost: null,
            Inner: CompositeEffect { Effects.Count: 0 }, WhenPaid: ChangeLifeEffect { Value: StaticValue { Value: 1 }, Who: null },
        }],
    } && ability.Id == printing.TriggerId && ability.Text == printing.Text && color.Color == printing.Color;

    internal static bool Supports(CardDefinition card, TriggeredAbility ability) =>
        ExactPrinting(card) is { } printing && Supports(printing, ability);

    internal static string? TriggerSource(ICardAbility ability) =>
        Triggers.TryGetValue(ability.Id, out var printing) && Supports(printing, ability) ? printing.Id : null;

    internal static bool Accept(MagicCardPool pool, CardDefinition card) => ExactPrinting(card) is { } printing
        && pool.GetAbilities(card) is [TriggeredAbility trigger] && Supports(printing, trigger)
        && pool.GetTargetSpecs(card).Count == 0 && pool.TargetsEntryOf(card.Id).Count == 0
        && MagicCardPool.StaticEffectsOf(card).Count == 0
        && pool.SpellEntryOf(card.Id) is ActivatedAbility { IsManaAbility: false, CanActivateOnSelf: true,
            Activation.Count: 0, Targets.Count: 0, Effects.Count: 0, Costs: [MagicManaCost { Cost: var castCost }] } spell
        && spell.Id == printing.SpellId && spell.Text == printing.Text && IsPrice(castCost) && IsPrice(pool.GetManaCost(card));

    private static bool IsPrice(MagicMana.ManaCost cost) => cost is { Value: 1, Colors.Count: 0 };

    // Evaluate the one committed cast supplied to the event collector, not the mana spent or
    // another object on the stack. The resulting targetless trigger has no dependency on that spell.
    private sealed record CastColor(string Color) : IEventAwareCondition
    {
        public bool IsMet(EffectContext context) => false;
        public string Describe() => $"a {Color} spell";
        public bool IsMetFor(EffectContext context, IReadOnlyList<CardInstanceId> subjects) =>
            subjects is [var spell] && context.State.Cards.TryGet(spell) is { Zone.Kind: ZoneKind.Stack }
            && MagicRules.HasCurrentColor(context.State, spell, Color);
    }
}
