// Author: Noa3. Copyright (c) 2026 Noa3. SPDX-License-Identifier: LicenseRef-TCGE-1.0 (see LICENSE.md)
// No AI training, no text and data mining: rights reserved under Art. 4(3) Directive (EU) 2019/790 and section 44b(3) UrhG.

using TCGEngine.XMage;
using TCGEngine.XMage.Bridge;
using Xunit;

namespace TCGEngine.Tests;

/// <summary>
/// What a pasted deck becomes for XMage, whose server loads a card by set and number only and looks for commanders in the
/// sideboard. Checked against the index the bridge carries, which is cut from XMage's own card database.
/// </summary>
public sealed class XmageDeckPrintingTests
{
    private static XmageDeck Read(string text)
    {
        Assert.True(XmageDeck.TryRead("deck", text, out var deck, out var error), error);
        Assert.True(deck!.TryWithPrintings(XmageCardIndex.Shared, out var printed, out error), error);
        foreach (var entry in printed.Main.Concat(printed.Sideboard))
            Assert.Equal(entry.Name, XmageCardIndex.Shared.Find(entry.SetCode, entry.CardNumber)?.Name);
        return printed;
    }

    [Theory]
    [InlineData("Lightning Bolt", "Lightning Bolt")]
    [InlineData("lightning bolt", "Lightning Bolt")]
    [InlineData("Lim-D\u00fbl's Vault", "Lim-Dul's Vault")]
    [InlineData("Urza\u2019s Tower", "Urza's Tower")]
    [InlineData("Fire // Ice", "Fire // Ice")]
    [InlineData("Fire/Ice", "Fire // Ice")]
    [InlineData("Delver of Secrets // Insectile Aberration", "Delver of Secrets")]
    [InlineData("Forest", "Forest")]
    public void ABareNameGetsAPrintingOfThatCard(string written, string name)
        => Assert.Equal(name, Assert.Single(Read("4 " + written).Main).Name);

    [Fact]
    public void ABareNamePrefersARegularSetAndNeverOneThatIsNotReleased()
    {
        Assert.Equal(("M11", "149"), Printing("Lightning Bolt"));
        Assert.Equal(("7ED", "67"), Printing("Counterspell"));
        var forest = XmageCardIndex.Shared.Set(Printing("Forest").SetCode)!;
        Assert.Equal(2, forest.Rank);
        Assert.True(string.CompareOrdinal(forest.Released, DateTime.UtcNow.ToString("yyyy-MM-dd")) <= 0, forest.Released);

        static (string SetCode, string CardNumber) Printing(string name)
            => XmageCardIndex.Shared.Printing(name) is { } found ? (found.SetCode, found.CardNumber) : default;
    }

    [Fact]
    public void APrintingOfTheCardIsKeptAndAnotherCardsNumberIsNot()
    {
        var kept = Assert.Single(Read("4 Lightning Bolt (LEA) 161").Main);
        Assert.Equal(("LEA", "161"), (kept.SetCode, kept.CardNumber));

        // LEA 160 is another card: the line's name decides, and its set is kept.
        var corrected = Assert.Single(Read("4 Lightning Bolt (LEA) 160").Main);
        Assert.Equal(("Lightning Bolt", "LEA", "161"), (corrected.Name, corrected.SetCode, corrected.CardNumber));
        Assert.Equal("LEA", Assert.Single(Read("4 Lightning Bolt (LEA)").Main).SetCode);

        // A code of another tool that XMage has no set for.
        Assert.Equal("Lightning Bolt", Assert.Single(Read("4 Lightning Bolt (ZZZZ) 9").Main).Name);
    }

    [Fact]
    public void ANameXmageDoesNotHaveIsRefusedByNameAndAnUnknownPrintingIsLeftToTheServer()
    {
        Assert.True(XmageDeck.TryRead("deck", "4 Forest\n1 No Such Card\n", out var bare, out _));
        Assert.False(bare!.TryWithPrintings(XmageCardIndex.Shared, out _, out var error));
        Assert.Contains("No Such Card", error);
        Assert.DoesNotContain("Forest", error);

        Assert.True(XmageDeck.TryRead("deck", "1 Card Of A Newer Set (NEW) 7", out var newer, out _));
        Assert.True(newer!.TryWithPrintings(XmageCardIndex.Shared, out var sent, out _));
        Assert.Equal(new XmageDeckEntry(1, "Card Of A Newer Set", "NEW", "7"), Assert.Single(sent.Main));
    }

    [Theory]
    [InlineData("NAME: Elves\nFORMAT: commander\nCOMMANDER: Dwynen, Gilt-Leaf Daen\n98 Forest\n1 Dwynen, Gilt-Leaf Daen\n1 Llanowar Elves\n")]
    [InlineData("NAME: Elves\nCOMMANDER: Dwynen, Gilt-Leaf Daen (ORI) 172\n98 Forest\n1 Llanowar Elves\n")]
    [InlineData("#name Elves\nCommander\n1 Dwynen, Gilt-Leaf Daen\n\nDeck\n98 Forest\n1 Llanowar Elves\n")]
    public void ACommanderGoesWhereXmageLooksForIt(string text)
    {
        var deck = Read(text);
        Assert.Equal("Elves", deck.Name);
        Assert.Equal("Dwynen, Gilt-Leaf Daen", Assert.Single(deck.Sideboard).Name);
        Assert.Equal(new[] { "Forest", "Llanowar Elves" }, deck.Main.Select(entry => entry.Name));
        Assert.Equal(1, deck.Commanders);
        Assert.Equal(100, deck.MainCards);
    }

    [Fact]
    public void PartnersASignatureSpellAndACompanionStandInTheSideboardOnce()
    {
        var partners = Read("COMMANDER: Kraum, Ludevic's Opus\nPARTNER: Tymna the Weaver\n98 Island\n1 Tymna the Weaver\n");
        Assert.Equal(new[] { "Kraum, Ludevic's Opus", "Tymna the Weaver" }, partners.Sideboard.Select(entry => entry.Name));
        Assert.Equal(98, partners.Main.Sum(entry => entry.Amount));

        var none = Read("COMMANDER: NONE\n60 Forest\n");
        Assert.Empty(none.Sideboard);

        // Arena lists the companion in its own section and in the sideboard.
        var arena = Read("Companion\n1 Lurrus of the Dream-Den\n\nDeck\n60 Swamp\n\nSideboard\n1 Lurrus of the Dream-Den\n2 Duress\n");
        Assert.Equal(new[] { ("Lurrus of the Dream-Den", 1), ("Duress", 2) }, arena.Sideboard.Select(entry => (entry.Name, entry.Amount)));
        Assert.Equal(0, arena.Commanders);
    }

    [Fact]
    public void TheServersOwnSentenceIsReadOutOfTheReflectionWrapper()
    {
        const string words = "Card not found - Ember Wisp - XXX - 1 in deck Mine.\n\nPossible reasons:\n - deck problem";
        var inner = JavaObject.WithDefaults(JavaClassDesc.Serializable("mage.game.GameException", 1,
            new JavaFieldDesc('L', "detailMessage", "Ljava/lang/String;"))).SetField("detailMessage", JavaValue.Text(words));
        var wrapper = JavaObject.WithDefaults(JavaClassDesc.Serializable("java.lang.reflect.InvocationTargetException", 2,
            new JavaFieldDesc('L', "detailMessage", "Ljava/lang/String;"), new JavaFieldDesc('L', "target", "Ljava/lang/Throwable;")))
            .SetField("detailMessage", JavaValue.Null).SetField("target", inner);
        var response = JavaObject.WithDefaults(XmageClasses.InvocationResponse).SetField("isException", JavaValue.Bool(true))
            .SetField("payload", JavaValue.Null).SetField("result", wrapper).SetField("sessionId", JavaValue.Null);

        var error = Assert.Throws<XmageRejectException>(() => RemotingChannel.Unwrap(response, "roomJoinTable"));
        Assert.Equal("mage.game.GameException", error.ServerClassName);
        Assert.Equal(words, error.ServerMessage);
        Assert.Equal("Card not found - Ember Wisp - XXX - 1 in deck Mine.", XmageText.FirstParagraph(words));
    }
}
