using System;
using System.IO;
using System.Text;

namespace Facturation.Platform.Ipc;

/// <summary>
/// How one message travels over the pipe: 4 bytes giving the length (little-endian), then that many bytes of UTF-8 text.
/// A byte stream has no message boundaries, so both sides must agree on this. The length is checked BEFORE any memory is reserved,
/// so a damaged or hostile length cannot make the service allocate gigabytes.
/// </summary>
public static class MessageFraming
{
    /// <summary>The largest message accepted, in bytes (1 MB). Bigger ones are a protocol error and the connection is dropped.</summary>
    public const int MaxMessageBytes = 1024 * 1024;

    private const int LengthBytes = 4;

    /// <summary>Sends <paramref name="text"/> as one message.</summary>
    public static void Write(Stream stream, string text)
    {
        var body = Encoding.UTF8.GetBytes(text);
        if (body.Length == 0 || body.Length > MaxMessageBytes)
        {
            throw new InvalidDataException("A message must be between 1 byte and " + MaxMessageBytes + " bytes.");
        }

        var frame = new byte[LengthBytes + body.Length];
        BitConverter.GetBytes(body.Length).CopyTo(frame, 0);
        body.CopyTo(frame, LengthBytes);
        stream.Write(frame, 0, frame.Length); // one write, so the length and the text are never separated
        stream.Flush();
    }

    /// <summary>
    /// Reads the next message. Returns null when the other side closed the connection cleanly between two messages.
    /// Throws <see cref="InvalidDataException"/> for a bad length, or <see cref="EndOfStreamException"/> when the connection ends in the middle of a message.
    /// </summary>
    public static string Read(Stream stream)
    {
        var header = new byte[LengthBytes];
        var first = stream.Read(header, 0, 1);
        if (first == 0)
        {
            return null;
        }

        ReadExactly(stream, header, 1, LengthBytes - 1);
        var length = BitConverter.ToInt32(header, 0);
        if (length <= 0 || length > MaxMessageBytes)
        {
            throw new InvalidDataException("Message length " + length + " is outside the allowed range.");
        }

        var body = new byte[length];
        ReadExactly(stream, body, 0, length);
        return Encoding.UTF8.GetString(body);
    }

    private static void ReadExactly(Stream stream, byte[] buffer, int offset, int count)
    {
        while (count > 0)
        {
            var read = stream.Read(buffer, offset, count);
            if (read == 0)
            {
                throw new EndOfStreamException("The connection ended in the middle of a message.");
            }

            offset += read;
            count -= read;
        }
    }
}
