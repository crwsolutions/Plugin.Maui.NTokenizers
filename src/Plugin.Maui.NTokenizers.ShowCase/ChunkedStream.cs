using System.Text;

namespace Plugin.Maui.NTokenizers.ShowCase;

/// <summary>
/// Appendable stream used to simulate an AI token stream: <see cref="Read"/> blocks
/// until data is available or <see cref="Complete"/> has been called. Safe for the
/// synchronous reads <see cref="StreamReader"/> performs on thread-pool threads.
/// </summary>
public sealed class ChunkedStream : Stream
{
    private readonly Queue<byte[]> _chunks = new();
    private readonly SemaphoreSlim _dataAvailable = new(0);
    private bool _completed;
    private bool _disposed;

    public override bool CanRead => true;
    public override bool CanSeek => false;
    public override bool CanWrite => false;
    public override long Length => throw new NotSupportedException();

    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    public override void Flush()
    {
    }

    /// <summary>Signals that no more data will be appended; pending <see cref="Read"/> calls see EOF.</summary>
    public void Complete()
    {
        lock (_chunks)
        {
            _completed = true;
        }
        _dataAvailable.Release();
    }

    /// <summary>Appends a chunk of data and wakes any pending <see cref="Read"/>.</summary>
    public void Append(byte[] data)
    {
        lock (_chunks)
        {
            if (_disposed)
            {
                return;
            }
            _chunks.Enqueue(data);
        }
        _dataAvailable.Release();
    }

    public override int Read(byte[] buffer, int offset, int count)
    {
        if (_disposed)
        {
            throw new ObjectDisposedException(nameof(ChunkedStream));
        }

        while (true)
        {
            byte[]? chunk;
            lock (_chunks)
            {
                if (_chunks.Count > 0)
                {
                    chunk = _chunks.Dequeue();
                }
                else if (_completed)
                {
                    return 0;
                }
                else
                {
                    chunk = null;
                }
            }

            if (chunk is not null)
            {
                int toCopy = Math.Min(count, chunk.Length);
                Buffer.BlockCopy(chunk, 0, buffer, offset, toCopy);
                if (toCopy < chunk.Length)
                {
                    lock (_chunks)
                    {
                        if (!_disposed)
                        {
                            _chunks.Enqueue(chunk.AsSpan(toCopy).ToArray());
                        }
                    }
                }
                return toCopy;
            }

            _dataAvailable.Wait();
        }
    }

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        if (disposing && !_disposed)
        {
            _disposed = true;
            _dataAvailable.Release();
        }
        base.Dispose(disposing);
    }
}
