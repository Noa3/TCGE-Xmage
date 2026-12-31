// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using System.Text.Json;
using TCGEngine.Core;

namespace TCGEngine.Games.Magic;

/// <summary>Pre-game identity metadata, never a guess from a permanent's current color or zone.</summary>
internal static class CommanderManaIdentity
{
    private const string Key = "magic.commander.color-identity";
    private const int Unavailable = 32;
    /// <summary>Instance id of the player's designated commander card (set at setup), for riders that read its types.</summary>
    internal const string CommanderCardKey = "magic.commander-card";
    /// <summary>Instance id of the player's second commander (CR 702.124), 0 without one; an older save has none.</summary>
    internal const string PartnerCardKey = "magic.partner-card";

    /// <summary>Whether this card is one of the player's commanders ("your commander" means either of two, CR 702.124d).</summary>
    internal static bool IsCommanderCard(MatchState state, PlayerId player, long cardId) =>
        cardId > 0 && (state.Player(player).Resources[CommanderCardKey] == cardId || state.Player(player).Resources[PartnerCardKey] == cardId);

    /// <summary>The player's commanders' instance ids (one, or two with a partner).</summary>
    internal static IEnumerable<long> CommanderCards(MatchState state, PlayerId player) =>
        new[] { state.Player(player).Resources[CommanderCardKey], state.Player(player).Resources[PartnerCardKey] }.Where(id => id > 0).Select(id => (long)id);

    /// <summary>Adds a second commander's identity to the first one's (CR 903.4: the colors of both commanders).</summary>
    internal static void AddPartner(MatchState state, PlayerId player, CardDefinition partner, string? fallbackIdentity = null)
    {
        var first = state.Player(player).Resources[Key];
        Assign(state, player, partner, fallbackIdentity);
        var second = state.Player(player).Resources[Key];
        state.Player(player).Resources.Set(Key, ((first | second) & Unavailable) != 0 ? Unavailable : first | second);
    }
    /// <summary>Prefix of the restricted-pool marker for mana produced by a spent-mana rider source (Path of Ancestry).</summary>
    internal const string SpentFromPrefix = "magic.spent-from:";
    private sealed record Entry(string Name, string ManaCost, string OracleText, string[] Colors);
    private static readonly Lazy<IReadOnlyDictionary<string, Entry>> Verified = new(() =>
    {
        using var stream = typeof(CommanderManaIdentity).Assembly.GetManifestResourceStream("TCGEngine.Games.Magic.VerifiedCommanderIdentities.json")
            ?? throw new InvalidOperationException("Missing verified Commander identity metadata.");
        var entries = JsonSerializer.Deserialize<Entry[]>(stream, new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
            ?? throw new InvalidOperationException("Invalid verified Commander identity metadata.");
        return entries.ToDictionary(e => e.Name, StringComparer.Ordinal);
    });

    /// <param name="fallbackIdentity">
    /// The commander's identity as letters of WUBRG from <see cref="MagicColorIdentity"/>, given for every format with a commander
    /// and a Commander game without a named format (MagicRules.CommanderIdentityTable.cs); null keeps the verified list alone.
    /// </param>
    internal static void Assign(MatchState state, PlayerId player, CardDefinition? commander, string? fallbackIdentity = null)
    {
        var mask = commander is null ? 0 : Unavailable;
        if (commander is not null && commander.HasType("Legendary") && commander.HasType("Creature")
            && Verified.Value.TryGetValue(commander.Name, out var entry)
            && commander.PrintedManaCost == entry.ManaCost && commander.OracleText == entry.OracleText)
        {
            mask = 0;
            foreach (var color in entry.Colors)
            {
                var index = color.Length == 1 ? "WUBRG".IndexOf(color[0]) : -1;
                if (index < 0) throw new InvalidOperationException("Invalid verified Commander identity color.");
                mask |= 1 << index;
            }
        }
        else if (commander is not null && fallbackIdentity is not null)
        {
            mask = 0;
            foreach (var letter in fallbackIdentity)
            {
                var index = "WUBRG".IndexOf(letter);
                if (index < 0) throw new InvalidOperationException("Invalid Commander identity color.");
                mask |= 1 << index;
            }
        }
        state.Player(player).Resources.Set(Key, mask);
    }

    internal static bool IsKnown(MatchState state, PlayerId player) =>
        state.Player(player).Resources.Amounts.TryGetValue(Key, out var mask) && mask is >= 0 and < Unavailable;

    internal static IReadOnlyList<MagicColors> Colors(MatchState state, PlayerId player)
    {
        if (!IsKnown(state, player)) return Array.Empty<MagicColors>();
        var mask = state.Player(player).Resources[Key];
        return AddAnyManaEffect.AllColours.Where((_, index) => (mask & (1 << index)) != 0).ToArray();
    }
}

/// <summary>"Pay life equal to the number of colors in your commanders' color identity" (War
/// Room): a life cost whose amount is the activating player's commander colour count, read
/// when the cost is validated and paid. Like LifeCost, Amount stays zero (life is not a pool).</summary>
public sealed record CommanderColorLifeCost : ICost
{
    public string ResourceType => string.Empty;
    public int Amount => 0;
    public string Describe() => "pay life equal to the number of colors in your commanders' color identity";

    internal int AmountFor(MatchState state, PlayerId player) => CommanderManaIdentity.Colors(state, player).Count;
}

/// <summary>One mana of a color in the activating controller's established Commander identity.</summary>
public sealed class AddCommanderIdentityManaEffect : EffectComponent
{
    public override string Id => "mana_commander_identity";
    public override string Describe() => "add one mana of a color in your commander's color identity";
    public override void Resolve(EffectContext ctx)
    {
        if (!CommanderManaIdentity.IsKnown(ctx.State, ctx.Controller))
            throw new InvalidOperationException("Commander color identity metadata is unavailable.");
        var colors = CommanderManaIdentity.Colors(ctx.State, ctx.Controller);
        if (colors.Count == 0) { ctx.Log("No commander colors; no mana produced."); return; }
        var mode = ctx.ChosenModeOrEmpty(0);
        var chosen = mode.Length == 0 ? colors[0] : colors.Single(c => mode.Equals(c.ToString(), StringComparison.OrdinalIgnoreCase)
            || mode.Equals(c.Letter().ToString(), StringComparison.OrdinalIgnoreCase));
        // Path of Ancestry: its mana is tagged with the source so the rider can tell whose
        // mana was spent on a cast; other identity lands (Command Tower) produce plain mana.
        var source = ctx.Resolution.Source;
        if (source.IsValid && ctx.State.Cards.TryGet(source) is { } sourceCard
            && PathManaTriggers.IsTaggedSource(ctx.State.Cards.GetDefinition(source)))
        {
            using var restricted = MagicMana.Restricting(CommanderManaIdentity.SpentFromPrefix + source.Value);
            MagicMana.AddProduced(ctx.State, ctx.Controller, source, chosen, 1, ctx.Runtime);
        }
        else MagicMana.AddProduced(ctx.State, ctx.Controller, source, chosen, 1, ctx.Runtime);
        ctx.Log($"{ctx.Controller} adds {{{chosen.Letter()}}} mana.");
    }
}
