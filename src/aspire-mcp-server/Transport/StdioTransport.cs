using System.Buffers;
using System.Text;
using AspireMcpServer.Protocol;

namespace AspireMcpServer.Transport;

/// <summary>
/// Serves MCP over newline-delimited JSON-RPC on a pair of text streams, normally standard input and standard output.
/// </summary>
/// <remarks>
/// Each input line holds one JSON-RPC message; blank lines are skipped. Each response is written as one line
/// terminated by <c>\n</c> and flushed immediately. Notifications produce no output. Writes are serialized through a
/// semaphore, so concurrent responses never interleave. The transport does not own its streams and does not dispose them.
/// </remarks>
public sealed class StdioTransport : IAsyncDisposable
{
    /// <summary>
    /// Default longest accepted message, in characters (4,194,304), excluding its line terminator.
    /// </summary>
    public const int DefaultMaxMessageChars = 4 * 1024 * 1024;

    private const int _minMaxMessageChars = 1024;
    private const int _readChunkChars = 4096;

    private readonly McpRequestDispatcher _dispatcher;
    private readonly TextReader _input;
    private readonly TextWriter _output;
    private readonly SemaphoreSlim _writeGate = new(1, 1);
    private readonly bool _ownsReaderWriter;
    private readonly int _maxMessageChars;

    // Read state, owned by RunAsync: a rented chunk and the unconsumed range [_readStart, _readEnd) inside it.
    private char[]? _readBuffer;
    private int _readStart;
    private int _readEnd;
    private bool _readInFlight;

    /// <summary>
    /// Creates a transport that reads requests from <paramref name="input"/> and writes responses to <paramref name="output"/>.
    /// </summary>
    /// <remarks>Messages longer than <see cref="DefaultMaxMessageChars"/> characters are rejected with an error response.</remarks>
    /// <param name="dispatcher">Routes each parsed request to its handler.</param>
    /// <param name="input">Source of newline-delimited JSON-RPC messages.</param>
    /// <param name="output">Destination for newline-delimited JSON-RPC responses.</param>
    /// <exception cref="ArgumentNullException">Any argument is <c>null</c>.</exception>
    public StdioTransport(McpRequestDispatcher dispatcher, TextReader input, TextWriter output)
        : this(dispatcher, input, output, DefaultMaxMessageChars)
    {
    }

    /// <summary>
    /// Creates a transport with an explicit limit on message length.
    /// </summary>
    /// <remarks>
    /// A line longer than <paramref name="maxMessageChars"/> is discarded up to its newline and answered with an
    /// <see cref="JsonRpcErrorCodes.InvalidRequest"/> error whose id is <c>null</c>. Memory use is bounded by the limit, not by the length of the
    /// rejected line. A trailing <c>\r</c> before the terminator does not count toward the limit.
    /// </remarks>
    /// <param name="dispatcher">Routes each parsed request to its handler.</param>
    /// <param name="input">Source of newline-delimited JSON-RPC messages.</param>
    /// <param name="output">Destination for newline-delimited JSON-RPC responses.</param>
    /// <param name="maxMessageChars">Longest accepted message in characters, excluding its line terminator. Must be at least 1024.</param>
    /// <exception cref="ArgumentNullException">Any argument is <c>null</c>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxMessageChars"/> is less than 1024.</exception>
    public StdioTransport(McpRequestDispatcher dispatcher, TextReader input, TextWriter output, int maxMessageChars)
        : this(dispatcher, input, output, maxMessageChars, ownsReaderWriter: false)
    {
    }

    private StdioTransport(McpRequestDispatcher dispatcher, TextReader input, TextWriter output, int maxMessageChars, bool ownsReaderWriter)
    {
        ArgumentNullException.ThrowIfNull(dispatcher);
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxMessageChars, _minMaxMessageChars);

        _dispatcher = dispatcher;
        _input = input;
        _output = output;
        _maxMessageChars = maxMessageChars;
        _ownsReaderWriter = ownsReaderWriter;
    }

    /// <summary>
    /// Creates a transport that reads UTF-8 requests from <paramref name="input"/> and writes UTF-8 responses to <paramref name="output"/>.
    /// </summary>
    /// <remarks>
    /// The transport wraps both streams in a UTF-8 reader and writer without a byte order mark, and terminates each
    /// response with <c>\n</c>. The reader and writer are disposed by <see cref="DisposeAsync"/>; the streams are not.
    /// </remarks>
    /// <param name="dispatcher">Routes each parsed request to its handler.</param>
    /// <param name="input">Stream carrying UTF-8 newline-delimited JSON-RPC messages.</param>
    /// <param name="output">Stream that receives UTF-8 newline-delimited JSON-RPC responses.</param>
    /// <returns>A transport bound to the given streams.</returns>
    /// <exception cref="ArgumentNullException">Any argument is <c>null</c>.</exception>
    public static StdioTransport ForStreams(McpRequestDispatcher dispatcher, Stream input, Stream output)
    {
        ArgumentNullException.ThrowIfNull(dispatcher);
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(output);

        var reader = new StreamReader(
            input,
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
            detectEncodingFromByteOrderMarks: false,
            bufferSize: 4096,
            leaveOpen: true);
        var writer = new StreamWriter(output, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), 4096, leaveOpen: true)
        {
            AutoFlush = false,
            NewLine = "\n",
        };

        return new StdioTransport(dispatcher, reader, writer, DefaultMaxMessageChars, ownsReaderWriter: true);
    }

    /// <summary>
    /// Creates a transport bound to the process standard input and standard output.
    /// </summary>
    /// <param name="dispatcher">Routes each parsed request to its handler.</param>
    /// <returns>A transport that reads UTF-8 requests from standard input and writes UTF-8 responses to standard output.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="dispatcher"/> is <c>null</c>.</exception>
    public static StdioTransport ForConsole(McpRequestDispatcher dispatcher)
    {
        ArgumentNullException.ThrowIfNull(dispatcher);

        // Raw process streams bypass Console.InputEncoding/OutputEncoding, which default to the OEM code page on Windows.
        return ForStreams(dispatcher, Console.OpenStandardInput(), Console.OpenStandardOutput());
    }

    /// <summary>
    /// Reads and answers messages until the input ends or <paramref name="ct"/> is canceled.
    /// </summary>
    /// <remarks>
    /// Cancellation does not interrupt a blocked read from a stream that ignores its token, so the read is raced
    /// against <paramref name="ct"/>. Cancellation ends the loop normally and does not throw.
    /// </remarks>
    /// <param name="ct">Cancellation token that stops the loop.</param>
    /// <returns>A task that completes when the input reaches end-of-file or <paramref name="ct"/> is canceled.</returns>
    public async Task RunAsync(CancellationToken ct)
    {
        _readBuffer ??= ArrayPool<char>.Shared.Rent(_readChunkChars);
        try
        {
            while (true)
            {
                var (line, oversized) = await ReadBoundedLineAsync(ct).ConfigureAwait(false);
                if (oversized)
                {
                    await WriteResponseAsync(
                        JsonRpcResponse.Failure(null, JsonRpcErrorCodes.InvalidRequest, $"Message exceeds the maximum length of {_maxMessageChars} characters."),
                        ct).ConfigureAwait(false);
                    continue;
                }

                if (line is null)
                {
                    return;
                }

                if (string.IsNullOrWhiteSpace(line))
                {
                    continue;
                }

                await HandleLineAsync(line, ct).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Shutdown requested: end the loop without surfacing the cancellation to the caller.
        }
        finally
        {
            ReleaseReadBuffer();
        }
    }

    /// <summary>
    /// Releases the write gate. Disposes the reader and writer created by <see cref="ForStreams"/>; never the underlying streams.
    /// </summary>
    /// <remarks>Dispose after <see cref="RunAsync"/> has returned; disposing while it runs is not supported.</remarks>
    /// <returns>A completed task.</returns>
    public ValueTask DisposeAsync()
    {
        if (_ownsReaderWriter)
        {
            _input.Dispose();
            _output.Dispose();
        }

        ReleaseReadBuffer();
        _writeGate.Dispose();
        return ValueTask.CompletedTask;
    }

    /// <summary>
    /// Reads the next line, enforcing the configured message limit. Returns <c>(null, false)</c> at end of input when nothing is pending.
    /// </summary>
    /// <remarks>
    /// A line that exceeds the limit is not buffered: its characters are dropped chunk by chunk until the terminator,
    /// and <c>(null, true)</c> is returned. Terminators are <c>\n</c> and <c>\r\n</c>; an unterminated final line is returned as-is.
    /// </remarks>
    private async Task<(string? Line, bool Oversized)> ReadBoundedLineAsync(CancellationToken ct)
    {
        // Accepting one extra character leaves room for the \r of a \r\n terminator on a line at the limit.
        var accumulationLimit = _maxMessageChars + 1;
        var line = new StringBuilder();
        var oversized = false;

        while (true)
        {
            if (_readStart == _readEnd)
            {
                _readStart = 0;
                _readInFlight = true;
                _readEnd = await _input.ReadAsync(_readBuffer!.AsMemory(0, _readChunkChars)).AsTask().WaitAsync(ct).ConfigureAwait(false);
                _readInFlight = false;

                if (_readEnd == 0)
                {
                    // End of input: an oversized line is still reported, so the client learns why nothing answered it.
                    if (oversized)
                    {
                        return (null, true);
                    }

                    return line.Length == 0 ? (null, false) : (line.ToString(), false);
                }
            }

            var newline = Array.IndexOf(_readBuffer!, '\n', _readStart, _readEnd - _readStart);
            var segmentEnd = newline < 0 ? _readEnd : newline;

            if (!oversized)
            {
                var segmentLength = segmentEnd - _readStart;
                if (line.Length + segmentLength > accumulationLimit)
                {
                    oversized = true;
                    line.Clear();
                }
                else
                {
                    line.Append(_readBuffer, _readStart, segmentLength);
                }
            }

            if (newline < 0)
            {
                _readStart = _readEnd;
                continue;
            }

            _readStart = newline + 1;
            if (oversized)
            {
                return (null, true);
            }

            if (line.Length > 0 && line[^1] == '\r')
            {
                line.Length--;
            }

            return line.Length > _maxMessageChars ? (null, true) : (line.ToString(), false);
        }
    }

    private void ReleaseReadBuffer()
    {
        if (_readBuffer is null)
        {
            return;
        }

        // A read still in flight may write into the chunk after we return it, so the chunk is abandoned to the GC instead.
        if (!_readInFlight)
        {
            ArrayPool<char>.Shared.Return(_readBuffer);
        }

        _readBuffer = null;
        _readStart = 0;
        _readEnd = 0;
        _readInFlight = false;
    }

    private async Task HandleLineAsync(string line, CancellationToken ct)
    {
        if (!JsonRpcSerializer.TryParseRequest(line, out var request, out var error, out var id))
        {
            // The id is recovered when the message is an object with a valid id; otherwise the response carries null.
            await WriteResponseAsync(JsonRpcResponse.Failure(id, error!.Code, error.Message), ct).ConfigureAwait(false);
            return;
        }

        JsonRpcResponse? response;
        try
        {
            response = await _dispatcher.DispatchAsync(request!, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // A notification gets no reply, even when it fails. The exception message is not echoed: it may hold paths or secrets.
            if (request!.Id is null)
            {
                return;
            }

            response = JsonRpcResponse.Failure(request.Id, JsonRpcErrorCodes.InternalError, "Internal error.");
        }

        if (response is not null)
        {
            await WriteResponseAsync(response, ct).ConfigureAwait(false);
        }
    }

    private async Task WriteResponseAsync(JsonRpcResponse response, CancellationToken ct)
    {
        var json = JsonRpcSerializer.Serialize(response);

        await _writeGate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            await _output.WriteAsync($"{json}\n").ConfigureAwait(false);
            await _output.FlushAsync().ConfigureAwait(false);
        }
        finally
        {
            _writeGate.Release();
        }
    }
}
