using Botlings.Model;
using Botlings.Server;
using Xunit;

namespace Botlings.Tests;

/// <summary>The ntfy side: which server and topic a config points at, and reading the subscription stream.</summary>
public sealed class NtfyRelayTests
{
    [Fact]
    public void A_message_line_gives_its_id_time_and_text()
    {
        var line = """{"id":"sPs71M8A2T","time":1764504000,"expires":1764547200,"event":"message","topic":"t","message":"v1.abc"}""";

        var message = NtfyRelay.ParseLine(line)!;

        Assert.Equal("sPs71M8A2T", message.Id);
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1764504000), message.Time);
        Assert.Equal("v1.abc", message.Text);
    }

    [Theory]
    [InlineData("""{"id":"a","time":1764504000,"event":"keepalive","topic":"t"}""")]
    [InlineData("""{"id":"a","time":1764504000,"event":"open","topic":"t"}""")]
    [InlineData("""{"id":"a","time":1764504000,"event":"message","topic":"t"}""")]
    [InlineData("not json")]
    [InlineData("")]
    [InlineData("[1,2]")]
    public void Anything_but_a_message_with_text_is_skipped(string line)
    {
        Assert.Null(NtfyRelay.ParseLine(line));
    }

    [Theory]
    [InlineData("botlings-7f3a9c2e4b1d", true)]
    [InlineData("a_b-C9", true)]
    [InlineData("", false)]
    [InlineData("../admin", false)]
    [InlineData("has space", false)]
    [InlineData("topic?x=1", false)]
    public void Only_a_plain_topic_name_turns_the_relay_on(string topic, bool on)
    {
        var config = new BotlingsConfig { Token = "secret", Relay = new RelaySettings { Topic = topic } };

        Assert.Equal(on, NtfyRelay.Enabled(config));
    }

    [Fact]
    public void The_relay_needs_the_peer_token_to_encrypt_with()
    {
        Assert.False(NtfyRelay.Enabled(new BotlingsConfig { Relay = new RelaySettings { Topic = "botlings-7f3a" } }));
        Assert.False(NtfyRelay.Enabled(new BotlingsConfig { Token = "secret" }));
    }

    [Theory]
    [InlineData("https://ntfy.sh", "https://ntfy.sh/botlings-1")]
    [InlineData("https://ntfy.example.com/", "https://ntfy.example.com/botlings-1")]
    [InlineData("http://192.168.1.10:8080", "http://192.168.1.10:8080/botlings-1")]
    public void The_topic_is_addressed_on_the_configured_server(string server, string expected)
    {
        var settings = new RelaySettings { Server = server, Topic = "botlings-1" };

        Assert.Equal(new Uri(expected), NtfyRelay.TopicUri(settings));
    }

    [Theory]
    [InlineData("ftp://ntfy.sh")]
    [InlineData("not a url")]
    [InlineData("file:///etc/passwd")]
    public void A_server_that_is_not_http_turns_the_relay_off(string server)
    {
        var config = new BotlingsConfig { Token = "secret", Relay = new RelaySettings { Server = server, Topic = "botlings-1" } };

        Assert.False(NtfyRelay.Enabled(config));
    }

    [Fact]
    public void A_relay_switched_off_stays_off_but_keeps_its_settings()
    {
        var config = new BotlingsConfig { Token = "secret", Relay = new RelaySettings { Topic = "botlings-1", Enabled = false } };

        Assert.False(NtfyRelay.Enabled(config));
    }
}
