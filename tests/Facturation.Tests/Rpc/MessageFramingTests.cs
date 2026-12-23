using System;
using System.IO;
using System.Text;
using Facturation.Platform.Ipc;
using Xunit;

namespace Facturation.Tests.Rpc;

public class MessageFramingTests
{
    private static MemoryStream Stream(params byte[] bytes) => new(bytes);

    [Fact]
    public void A_message_survives_a_round_trip_including_accents()
    {
        var stream = new MemoryStream();
        MessageFraming.Write(stream, "Épicerie « Ça va » 100,50 DA");
        stream.Position = 0;
        Assert.Equal("Épicerie « Ça va » 100,50 DA", MessageFraming.Read(stream));
    }

    [Fact]
    public void Two_messages_in_a_row_are_read_one_by_one_and_the_end_is_null()
    {
        var stream = new MemoryStream();
        MessageFraming.Write(stream, "a");
        MessageFraming.Write(stream, "bb");
        stream.Position = 0;
        Assert.Equal("a", MessageFraming.Read(stream));
        Assert.Equal("bb", MessageFraming.Read(stream));
        Assert.Null(MessageFraming.Read(stream));
    }

    [Fact]
    public void A_length_above_the_cap_is_refused_before_anything_is_reserved()
    {
        var length = BitConverter.GetBytes(MessageFraming.MaxMessageBytes + 1);
        Assert.Throws<InvalidDataException>(() => MessageFraming.Read(Stream(length)));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(int.MaxValue)]
    [InlineData(int.MinValue)]
    public void Zero_negative_or_enormous_lengths_are_refused(int length)
    {
        Assert.Throws<InvalidDataException>(() => MessageFraming.Read(Stream(BitConverter.GetBytes(length))));
    }

    [Fact]
    public void A_message_cut_short_is_reported_not_returned_half_read()
    {
        var bytes = new byte[4 + 3];
        BitConverter.GetBytes(10).CopyTo(bytes, 0);
        Encoding.UTF8.GetBytes("abc").CopyTo(bytes, 4);
        Assert.Throws<EndOfStreamException>(() => MessageFraming.Read(Stream(bytes)));
    }

    [Fact]
    public void A_header_cut_short_is_reported()
    {
        Assert.Throws<EndOfStreamException>(() => MessageFraming.Read(Stream(1, 0)));
    }

    [Fact]
    public void Writing_an_empty_or_oversized_message_is_refused()
    {
        Assert.Throws<InvalidDataException>(() => MessageFraming.Write(new MemoryStream(), string.Empty));
        Assert.Throws<InvalidDataException>(() => MessageFraming.Write(new MemoryStream(), new string('x', MessageFraming.MaxMessageBytes + 1)));
    }
}
