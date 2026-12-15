using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Text;
using ComplianceWatch.Platform;
using ComplianceWatch.Platform.Adapters;

namespace ComplianceWatch.Tests;

/// <summary>
/// The malware scanner's adapter against a stand-in clamd on a local socket: only a verdict
/// is a verdict, and a scanner that is missing, silent or confused is an error (CAS-05, D-101).
/// </summary>
public sealed class ScannerTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static ClamdScanner On(int port, int timeoutSeconds = 5) => new(new Settings
    {
        Environment = "test", DatabaseUrl = "", MigratorDatabaseUrl = "", AppBaseUrl = "",
        ScannerHost = "127.0.0.1", ScannerPort = port, ScannerTimeoutSeconds = timeoutSeconds,
    });

    /// <summary>A clamd that reads one INSTREAM upload and answers with the reply, or never answers when it is null.</summary>
    private static (int Port, Task<byte[]> Received) Clamd(string? reply)
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var received = Task.Run(async () =>
        {
            using var _ = listener;
            using var client = await listener.AcceptTcpClientAsync(Ct);
            var net = client.GetStream();
            var command = new byte[10];
            await net.ReadExactlyAsync(command, Ct);
            Assert.Equal("zINSTREAM\0", Encoding.ASCII.GetString(command));
            using var file = new MemoryStream();
            var size = new byte[4];
            while (true)
            {
                await net.ReadExactlyAsync(size, Ct);
                var length = BinaryPrimitives.ReadInt32BigEndian(size);
                if (length == 0) break;
                var chunk = new byte[length];
                await net.ReadExactlyAsync(chunk, Ct);
                file.Write(chunk);
            }
            if (reply is null) await Task.Delay(Timeout.Infinite, Ct);
            else await net.WriteAsync(Encoding.ASCII.GetBytes(reply), Ct);
            return file.ToArray();
        }, Ct);
        return (((IPEndPoint)listener.LocalEndpoint).Port, received);
    }

    [Theory]
    [InlineData("stream: OK\0", ScanVerdict.Clean, null)]
    [InlineData("stream: Win.Test.EICAR_HDB-1 FOUND\0", ScanVerdict.Infected, "Win.Test.EICAR_HDB-1")]
    [InlineData("stream: Eicar-Signature(44d88612fea8a8f36de82e1278abb02f:68) FOUND\0", ScanVerdict.Infected, "Eicar-Signature")]
    public void Only_OK_is_clean_and_only_FOUND_is_infected_with_the_signatures_name(string reply, ScanVerdict verdict, string? signature) =>
        Assert.Equal(new ScanResult(verdict, signature), ClamdScanner.Parse(Encoding.ASCII.GetBytes(reply)));

    [Theory]
    [InlineData("")]
    [InlineData("\0")]
    [InlineData("stream: OK")]
    [InlineData("stream: OK\n\0")]
    [InlineData("stream: OK\0stream: OK\0")]
    [InlineData("OK\0")]
    [InlineData("stream: FOUND\0")]
    [InlineData("stream: Win.Test FOUND\n\0")]
    [InlineData("INSTREAM size limit exceeded. ERROR\0")]
    [InlineData("stream: Can't allocate memory ERROR\0")]
    public void Any_other_answer_is_an_error_and_never_a_verdict(string reply) =>
        Assert.Throws<InvalidDataException>(() => ClamdScanner.Parse(Encoding.ASCII.GetBytes(reply)));

    [Fact]
    public async Task The_whole_file_is_sent_and_the_scanners_finding_is_answered()
    {
        var file = new byte[150_000];
        Random.Shared.NextBytes(file);
        var (port, received) = Clamd("stream: Win.Test.EICAR_HDB-1 FOUND\0");

        var result = await On(port).Scan(new MemoryStream(file), Ct);

        Assert.Equal(new ScanResult(ScanVerdict.Infected, "Win.Test.EICAR_HDB-1"), result);
        Assert.Equal(file, await received);
    }

    [Fact]
    public async Task A_scanner_that_answers_an_error_is_not_a_virus()
    {
        var (port, _) = Clamd("INSTREAM size limit exceeded. ERROR\0");
        await Assert.ThrowsAsync<InvalidDataException>(() => On(port).Scan(new MemoryStream([1, 2, 3]), Ct));
    }

    [Fact]
    public async Task A_scanner_that_does_not_answer_in_time_is_a_timeout_and_not_a_verdict()
    {
        var (port, _) = Clamd(reply: null);
        await Assert.ThrowsAsync<TimeoutException>(() => On(port, timeoutSeconds: 1).Scan(new MemoryStream([1, 2, 3]), Ct));
    }

    [Fact]
    public async Task A_scanner_that_is_not_there_is_an_error_and_not_a_verdict()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        await Assert.ThrowsAsync<SocketException>(() => On(port).Scan(new MemoryStream([1, 2, 3]), Ct));
    }
}
