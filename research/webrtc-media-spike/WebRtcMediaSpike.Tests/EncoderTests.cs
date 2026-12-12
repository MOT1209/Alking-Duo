using AlkingDuo.Prototype;
using Xunit;

namespace AlkingDuo.Prototype.Tests;

/// <summary>
/// Tests for the Media Foundation H.264 Encoder wrapper (Stage A/B prototype).
/// Note: These tests verify the wrapper structure and interfaces.
// They don't require actual Media Foundation initialization since this is a prototype.
</summary>
public class EncoderTests
{
    [Fact]
    /// <summary>
    /// Test that TestPatternSource generates valid frames with correct dimensions.
    /// </summary>
    public void TestPatternSource_GeneratesValidFrame()
    {
        // Arrange
        var source = new TestPatternSource();

        // Act
        var frame = source.GetNextFrameAsync(default).Result;

        // Assert
        Assert.NotNull(frame.RawData);
        Assert.Equal(640, frame.Width);
        Assert.Equal(480, frame.Height);
        Assert.True(frame.IsKeyFrame);
        Assert.False(frame.EndOfStream);
        Assert.Equal(15.0, source.Fps, precision: 1);
    }

    [Fact]
    /// <summary>
    /// Test that TestPatternSource generates consistent dimensions across frames.
    /// </summary>
    public void TestPatternSource_ConsistentDimensions()
    {
        // Arrange
        var source = new TestPatternSource();

        // Act
        var frame1 = source.GetNextFrameAsync(default).Result;
        var frame2 = source.GetNextFrameAsync(default).Result;

        // Assert
        Assert.Equal(frame1.Width, frame2.Width);
        Assert.Equal(frame1.Height, frame2.Height);
    }

    [Fact]
    /// <summary>
    /// Test that encoder wrapper is properly initialized with test source.
    /// </summary>
    public void MediaFoundationH264Encoder_InitializedWithTestSource()
    {
        // Arrange
        var source = new TestPatternSource();
        var encoder = new MediaFoundationH264Encoder(source, bitrateKbps: 1000, fps: 15.0);

        // Act & Assert - should not throw
        Assert.NotNull(encoder);
    }

    [Fact]
    /// <summary>
    /// Test that encoder can be disposed without errors.
    /// </summary>
    public void MediaFoundationH264Encoder_Dispose_NoErrors()
    {
        // Arrange
        var source = new TestPatternSource();
        var encoder = new MediaFoundationH264Encoder(source);

        // Act
        encoder.Dispose();

        // Assert - should not throw
    }
}