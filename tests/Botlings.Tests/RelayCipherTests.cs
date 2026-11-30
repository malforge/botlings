using Botlings.Model;
using Botlings.Server;
using Xunit;

namespace Botlings.Tests;

/// <summary>A relay carries only sealed digests: unreadable and unforgeable without the peer token.</summary>
public sealed class RelayCipherTests
{
    static readonly DateTimeOffset Sent = new(2026, 11, 30, 12, 0, 0, TimeSpan.Zero);

    static RelayDigest Digest(string detail = "PR 1234") => new("HOME", Sent, Sent.AddMinutes(5), false,
        [new AgentSnapshot("HOME/Ida", "Ida", "HOME", AgentState.WaitingPr, detail, Sent, true, false, 115, 1,
            SessionUrl: "https://claude.ai/code/session_01ABC")]);

    [Fact]
    public void A_sealed_digest_opens_with_the_same_token_and_topic()
    {
        var cipher = new RelayCipher("secret", "botlings-topic");

        var opened = cipher.Open(cipher.Seal(Digest()))!;

        Assert.Equal("HOME", opened.Host);
        Assert.Equal(Sent, opened.SentAt);
        Assert.Equal(Sent.AddMinutes(5), opened.NextBy);
        var agent = Assert.Single(opened.Agents);
        Assert.Equal("PR 1234", agent.Detail);
        Assert.Equal("https://claude.ai/code/session_01ABC", agent.SessionUrl);
    }

    [Fact]
    public void The_relay_sees_none_of_the_content()
    {
        var sealedText = new RelayCipher("secret", "botlings-topic").Seal(Digest());

        Assert.DoesNotContain("HOME", sealedText);
        Assert.DoesNotContain("Ida", sealedText);
        Assert.DoesNotContain("1234", sealedText);
    }

    [Fact]
    public void Sealing_the_same_digest_twice_gives_different_text()
    {
        var cipher = new RelayCipher("secret", "botlings-topic");

        Assert.NotEqual(cipher.Seal(Digest()), cipher.Seal(Digest()));
    }

    [Theory]
    [InlineData("other", "botlings-topic")]
    [InlineData("secret", "another-topic")]
    public void A_digest_does_not_open_with_another_token_or_topic(string token, string topic)
    {
        var sealedText = new RelayCipher("secret", "botlings-topic").Seal(Digest());

        Assert.Null(new RelayCipher(token, topic).Open(sealedText));
    }

    [Fact]
    public void A_tampered_or_foreign_message_is_refused()
    {
        var cipher = new RelayCipher("secret", "botlings-topic");
        var sealedText = cipher.Seal(Digest());
        var flipped = sealedText[..^6] + (sealedText[^6] == 'A' ? 'B' : 'A') + sealedText[^5..];

        Assert.Null(cipher.Open(flipped));
        Assert.Null(cipher.Open("hello from a stranger"));
        Assert.Null(cipher.Open(""));
        Assert.Null(cipher.Open(new string('A', 100_000)));
    }

    [Fact]
    public void A_digest_fits_one_relay_message()
    {
        var cipher = new RelayCipher("secret", "botlings-topic");
        var agents = Enumerable.Range(1, 12).Select(i => new AgentSnapshot($"HOME/Agent{i}", $"Agent{i}", "HOME",
            AgentState.NeedsYou, new string('x', PeerInput.MaxText), Sent, false, false, i * 20, i,
            SessionUrl: $"https://claude.ai/code/session_01ABCDEFGHIJKLMNOPQRSTU{i:00}")).ToList();

        var sealedText = cipher.Seal(new RelayDigest("HOME", Sent, Sent.AddMinutes(5), false, agents));

        Assert.True(sealedText.Length <= RelayCipher.MaxMessage, $"{sealedText.Length} characters");
    }
}
