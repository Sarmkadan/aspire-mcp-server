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
    private readonly McpRequestDispatcher _dispatcher;
    private readonly TextReader _input;
    private readonly TextWriter _output;
    private readonly SemaphoreSlim _writeGate = new(1, 1);
    private readonly bool _ownsReaderWriter;

    /// <summary>
    /// Creates a transport that reads requests from <paramref name="input"/> and writes responses to <paramref name="output"/>.
    /// </summary>
    /// <param name="dispatcher">Routes each parsed request to its handler.</param>
    /// <param name="input">Source of newline-delimited JSON-RPC messages.</param>
    /// <param name="output">Destination for newline-delimited JSON-RPC responses.</param>
    /// <exception cref="ArgumentNullException">Any argument is <c>null</c>.</exception>
    public StdioTransport(McpRequestDispatcher dispatcher, TextReader input, TextWriter output)
        : this(dispatcher, input, output, ownsReaderWriter: false)
    {
    }

    private StdioTransport(McpRequestDispatcher dispatcher, TextReader input, TextWriter output, bool ownsReaderWriter)
    {
        ArgumentNullException.ThrowIfNull(dispatcher);
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(output);

        _dispatcher = dispatcher;
        _input = input;
        _output = output;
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

        return new StdioTransport(dispatcher, reader, writer, ownsReaderWriter: true);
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
        try
        {
            while (true)
            {
                var line = await _input.ReadLineAsync(ct).AsTask().WaitAsync(ct).ConfigureAwait(false);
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

        _writeGate.Dispose();
        return ValueTask.CompletedTask;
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
