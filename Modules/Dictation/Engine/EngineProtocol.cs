using System;
using System.Buffers.Binary;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace AgyPet.Modules.Dictation.Engine;

// Pod and its engine process talk over the process's own stdin and stdout, so nothing else on the PC can join in.
// Each message: 1 byte kind, 4 bytes id, 4 bytes length, then the body.
internal enum EngineMessage : byte { Load = 1, Transcribe = 2, Cancel = 3, Loaded = 10, Text = 11, Failed = 12 }

internal static class EngineProtocol
{
    public const string Command = "dictation-engine";
    private const int HeaderSize = 9, MaxBody = 64 << 20; // about 17 minutes of sound

    public static void Write(Stream stream, EngineMessage kind, int id, ReadOnlySpan<byte> body)
    {
        Span<byte> header = stackalloc byte[HeaderSize];
        header[0] = (byte)kind;
        BinaryPrimitives.WriteInt32LittleEndian(header[1..], id);
        BinaryPrimitives.WriteInt32LittleEndian(header[5..], body.Length);
        stream.Write(header);
        stream.Write(body);
        stream.Flush();
    }

    // Null when the other side has gone.
    public static async Task<(EngineMessage Kind, int Id, byte[] Body)?> ReadAsync(Stream stream, CancellationToken ct = default)
    {
        var header = new byte[HeaderSize];
        if (await stream.ReadAtLeastAsync(header, HeaderSize, throwOnEndOfStream: false, ct).ConfigureAwait(false) < HeaderSize) return null;
        int length = BinaryPrimitives.ReadInt32LittleEndian(header.AsSpan(5));
        if (length is < 0 or > MaxBody) throw new InvalidDataException("Bad message length");
        var body = new byte[length];
        if (await stream.ReadAtLeastAsync(body, length, throwOnEndOfStream: false, ct).ConfigureAwait(false) < length) return null;
        return ((EngineMessage)header[0], BinaryPrimitives.ReadInt32LittleEndian(header.AsSpan(1)), body);
    }
}
