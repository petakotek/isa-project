using System.Buffers.Binary;
using System.Text.RegularExpressions;

namespace proxyProject.Tests;
// This test helper was generated with the help of an AI tool (Codex)
// and subsequently adapted by the author.

internal static class LoggingAcceptanceAssertions
{
    private const int DnsHeaderLength = 12;
    private const int QuestionCountOffset = 4;
    private const int AnswerCountOffset = 6;
    private const int AuthorityCountOffset = 8;
    private const byte ResponseFlag = 0x80;
    private const byte AuthoritativeFlag = 0x04;
    private const byte RcodeMask = 0x0f;

    // Copied verbatim from assigment, Query log. Independent of production Logger.
    private static readonly Regex AssignmentLog = new(
        """^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}(Z|[+-]\d{2}:\d{2}) ((?:\d{1,3}\.){3}\d{1,3}|\[[0-9a-f:]+\]):\d{1,5} (-|\.|(?:(?:[^\sA-Z\\.;()@$"]|\\[0-9]{3}|\\[.;()@$"\\])+\.)+) (-|[A-Z][A-Z0-9-]*|TYPE\d+) (local|blocked|forwarded|invalid|dropped) (-|[A-Z]+|RCODE\d+)$""",
        RegexOptions.CultureInvariant);

    public static void AssertResponseMatchesQuery(byte[] response, byte[] query, int expectedRcode)
    {
        Assert.True(response.Length >= query.Length, "Response must include the complete question.");
        Assert.Equal(query[..2], response[..2]);
        Assert.True((response[2] & ResponseFlag) != 0, "Expected QR=1.");
        Assert.Equal(expectedRcode, response[3] & RcodeMask);
        Assert.Equal(1, ReadRecordCount(response, QuestionCountOffset));
        Assert.Equal(query[DnsHeaderLength..], response[DnsHeaderLength..query.Length]);
    }

    public static void AssertAuthoritativeResponse(byte[] response) =>
        Assert.True((response[2] & AuthoritativeFlag) != 0, "A loaded-zone answer must be authoritative.");

    public static void AssertRecordCounts(byte[] response, int expectedAnswers, int expectedAuthorities)
    {
        Assert.Equal(expectedAnswers, ReadRecordCount(response, AnswerCountOffset));
        Assert.Equal(expectedAuthorities, ReadRecordCount(response, AuthorityCountOffset));
    }

    public static void AssertLogsMatch(string stdout, IEnumerable<string> expectedEntries)
    {
        Assert.True(stdout.EndsWith('\n'), $"Expected flushed, newline-terminated logs. Got: {stdout}");
        string[] lines = stdout[..^1].Split('\n');
        foreach (string line in lines)
            Assert.True(AssignmentLog.IsMatch(line), $"Stdout line does not match assignment regex: {line}");

        // Remove only timestamps. Sorting permits any order and preserves duplicates.
        string[] actualEntries = lines.Select(RemoveTimestamp).Order(StringComparer.Ordinal).ToArray();
        string[] expected = expectedEntries.Order(StringComparer.Ordinal).ToArray();
        Assert.Equal(expected, actualEntries);
    }

    private static int ReadRecordCount(byte[] message, int offset) =>
        BinaryPrimitives.ReadUInt16BigEndian(message.AsSpan(offset, sizeof(ushort)));

    private static string RemoveTimestamp(string line) => line[(line.IndexOf(' ') + 1)..];
}
