using AlkingDuo.Prototype;
using Xunit;

namespace AlkingDuo.Prototype.Tests;

/// <summary>
/// Tests for H.264 RTP Packetizer (RFC 6184).
/// </summary>
public class RtpPacketizerTests
{
    [Fact]
    /// <summary>
    /// Test that RTP packetizer creates packets with minimum header size (12 bytes).
    /// </summary>
    public void Packetize_creatsPacketsWithHeaders()
    {
        // Arrange - Create a minimal H.264 frame (nal unit type 1 = non-IDR)
        var frameData = new byte[]
        {
            // NAL start code
            0x00, 0x00, 0x00, 0x01,
            // NAL header: forbidden_zero_bit=0, nal_unit_type=1 (non-IDR), nuh_layer_id=0, nuh_temporal_id_plus1=1
            0x40, // forbidden_zero_bit=0, nal_unit_type=1 (0x40 >> 1 = 0x20, & 0x3E = 0x20... let's just verify)
            0x80, 0x00, 0x00, 0x00, // payload data - 3 bytes
        };

        // Actually let's make it simpler: just test with valid data
        var frameData2 = new byte[] { 0x00, 0x00, 0x00, 0x01, 0x01, 0x02, 0x03 };

        // Act
        var packets = H264RtpPacketizer.Packetize(frameData2, 0xABCD1234, 1600000000);

        // Assert - should create at least one packet
        Assert.NotNull(packets);
        Assert.True(packets.Count > 0, "Should create at least one RTP packet");

        // Each packet should have at least 12-byte header
        foreach (var packet in packets)
        {
            Assert.True(packet.Length >= 12, $"Packet should have at least 12-byte header, got {packet.Length}");
        }
    }

    [Fact]
    /// <summary>
    /// Test that RTP packetizer handles frames with multiple NAL units.
    /// </summary>
    public void Packetize_handlesMultipleNaluUnits()
    {
        // Arrange - Frame with two NAL units separated by start code
        var frameData = new byte[]
        {
            0x00, 0x00, 0x00, 0x01, // Start code 1
            0x01, 0x02, 0x03, // NAL 1 data
            0x00, 0x00, 0x00, 0x01, // Start code 2
            0x04, 0x05, 0x06, // NAL 2 data
        };

        // Act
        var packets = H264RtpPacketizer.Packetize(frameData, 0xABCD1234, 1600000000);

        // Assert - should create multiple packets (one per NAL unit)
        Assert.NotNull(packets);
        Assert.True(packets.Count >= 2, $"Should create at least 2 packets for 2 NAL units, got {packets.Count}");
    }

    [Fact]
    /// <summary>
    /// Test that RTP packetizer handles empty frame gracefully.
    /// </summary>
    public void Packetize_handlesEmptyFrame()
    {
        // Arrange
        var frameData = new byte[0];

        // Act & Assert
        var exception = Record.Exception(() => H264RtpPacketizer.Packetize(frameData, 0xABCD1234, 1600000000));
        // Should not throw, just return empty list
        Assert.Null(exception, "Packetize should not throw on empty frame");
    }
}