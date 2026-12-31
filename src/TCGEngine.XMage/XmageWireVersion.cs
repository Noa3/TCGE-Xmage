using System.Globalization;

namespace TCGEngine.XMage;

/// <summary>
/// The protocol version of an XMage server, such as <c>1.4.64-V1</c>, and what this layer knows about it.
/// </summary>
/// <remarks>
/// <para>
/// WHY A CLIENT HAS TO SPEAK MORE THAN ONE. XMage's server compares the version object of <c>connectUser</c> with its
/// own and throws unless the two are equal (<c>MageServerImpl.connectUser</c>, <c>MageVersion.compareTo</c>), and a
/// release appears about once a month, on the public servers the same day. A client with one version compiled in is
/// locked out by the next release. <c>getServerState</c> is the way in: it "must work without auth and with diff
/// versions" (<c>MageServerImpl.getServerState</c>), so the version is asked first and then spoken.
/// </para>
/// <para>
/// WHAT DIFFERS BETWEEN TWO VERSIONS. Reading is no concern: a Java stream describes its own classes. What this client
/// WRITES has to carry the <c>serialVersionUID</c> the server computed for its class, or the server drops the call.
/// <c>tools/xmage/wire-uids.sh</c> reads those numbers out of a release's own jars; its listings are the fixtures
/// <c>tests/fixtures/xmage/uids-*.txt</c>, and the catalog is tested against each of them.
/// </para>
/// </remarks>
public readonly record struct XmageWireVersion(int Major, int Minor, int Release, string Info) : IComparable<XmageWireVersion>
{
    /// <summary>The version of the recorded session in <c>tests/fixtures/xmage/2026-12-11-beta</c>, and the oldest one this layer writes classes for.</summary>
    public static readonly XmageWireVersion Oldest = new(1, 4, 63, "V2");

    /// <summary>The newest version whose jars the class catalog was compared with.</summary>
    public static readonly XmageWireVersion Newest = new(1, 4, 64, "V1");

    /// <summary>The first release that pins the <c>serialVersionUID</c> of the player settings to 1 instead of leaving it to the compiler.</summary>
    private static readonly XmageWireVersion FirstPinnedSettings = new(1, 4, 64, "V1");

    /// <summary>Reads <c>MAJOR.MINOR.RELEASE-INFO</c>.</summary>
    /// <exception cref="ArgumentException">The text is not such a version.</exception>
    public static XmageWireVersion Parse(string text) => TryParse(text, out var version)
        ? version
        : throw new ArgumentException($"an XMage protocol version reads MAJOR.MINOR.RELEASE-INFO, got '{text}'", nameof(text));

    /// <summary>Reads <c>MAJOR.MINOR.RELEASE-INFO</c>, or answers false.</summary>
    public static bool TryParse(string? text, out XmageWireVersion version)
    {
        version = default;
        var dash = text?.IndexOf('-') ?? -1;
        if (dash <= 0 || dash == text!.Length - 1) return false;
        var numbers = text[..dash].Split('.');
        if (numbers.Length != 3 || !Number(numbers[0], out var major) || !Number(numbers[1], out var minor)
            || !Number(numbers[2], out var release)) return false;
        version = new XmageWireVersion(major, minor, release, text[(dash + 1)..]);
        return true;

        static bool Number(string part, out int value)
            => int.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out value);
    }

    /// <summary>
    /// True for a version older than every one this layer has the class numbers of. Such a server cannot be spoken to:
    /// its numbers were never read, and guessing them only moves the failure into the first call.
    /// </summary>
    public bool IsTooOld => CompareTo(Oldest) < 0;

    /// <summary>
    /// True for a release that came out after this build. It is tried all the same - most releases change cards and
    /// not one written class - but a failure there has a likely reason, and a player should read it.
    /// </summary>
    public bool IsUntested => CompareTo(Newest) > 0;

    /// <summary>Whether the player settings carry the pinned number (see <see cref="XmageClasses.WrittenFor"/>).</summary>
    internal bool PinsSettings => CompareTo(FirstPinnedSettings) >= 0;

    /// <summary>XMage's own order: the three numbers, then the release info as text (<c>MageVersion.compareTo</c>).</summary>
    public int CompareTo(XmageWireVersion other)
    {
        var order = Major.CompareTo(other.Major);
        if (order == 0) order = Minor.CompareTo(other.Minor);
        if (order == 0) order = Release.CompareTo(other.Release);
        return order == 0 ? string.CompareOrdinal(Info ?? "", other.Info ?? "") : order;
    }

    public override string ToString()
        => string.Create(CultureInfo.InvariantCulture, $"{Major}.{Minor}.{Release}-{Info}");
}
