using System.Text;

namespace Plugin.Maui.NTokenizers.Maui.App;

/// <summary>
/// Appendable stream used to simulate an AI token stream: <see cref="Read"/> blocks
/// until data is available or <see cref="Complete"/> has been called. Safe for the
/// synchronous reads <see cref="StreamReader"/> performs on thread-pool threads.
/// (Copied from the ShowCase — it is demo code, not library API.)
/// </summary>
public sealed class ChunkedStream : Stream
{
    private readonly Queue<byte[]> chunks = new();
    private readonly SemaphoreSlim dataAvailable = new(0);
    private bool completed;
    private bool disposed;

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
        lock (chunks)
        {
            completed = true;
        }
        dataAvailable.Release();
    }

    /// <summary>Appends a chunk of data and wakes any pending <see cref="Read"/>.</summary>
    public void Append(byte[] data)
    {
        lock (chunks)
        {
            if (disposed)
            {
                return;
            }
            chunks.Enqueue(data);
        }
        dataAvailable.Release();
    }

    public override int Read(byte[] buffer, int offset, int count)
    {
        if (disposed)
        {
            throw new ObjectDisposedException(nameof(ChunkedStream));
        }

        while (true)
        {
            byte[]? chunk;
            lock (chunks)
            {
                if (chunks.Count > 0)
                {
                    chunk = chunks.Dequeue();
                }
                else if (completed)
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
                    lock (chunks)
                    {
                        if (!disposed)
                        {
                            chunks.Enqueue(chunk.AsSpan(toCopy).ToArray());
                        }
                    }
                }
                return toCopy;
            }

            dataAvailable.Wait();
        }
    }

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        if (disposing && !disposed)
        {
            disposed = true;
            dataAvailable.Release();
        }
        base.Dispose(disposing);
    }
}