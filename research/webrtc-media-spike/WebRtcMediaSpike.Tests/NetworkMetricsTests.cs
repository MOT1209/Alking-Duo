using AlkingDuo.Prototype.AdaptiveQuality;
using Xunit;

namespace AlkingDuo.Prototype.Tests;

/// <summary>
/// Tests for AdaptiveQualityController and NetworkMetrics.
/// </summary>
public class AdaptiveQualityTests
{
    [Fact]
    /// <summary>
    /// Test that AdaptiveQualityController starts at Medium quality level.
    /// </summary>
    public void AdaptiveQualityController_StartsAtMedium()
    {
        // Arrange
        var controller = new AdaptiveQualityController();

        // Assert
        Assert.Equal(QualityLevel.Medium, controller.CurrentLevel);
    }

    [Fact]
    /// <summary>
    /// Test that controller updates metrics without errors.
    /// </summary>
    public void AdaptiveQualityController_UpdatesMetrics()
    {
        // Arrange
        var controller = new AdaptiveQualityController();

        // Act
        var metrics = new NetworkMetrics
        {
            RttMs = 50.0,
            PacketLossPct = 1.0,
            JitterMs = 5.0,
            AvailableBitrateKbps = 5000.0,
            CurrentSendingBitrateKbps = 3000.0,
            EncoderLatencyMs = 20.0,
            FrameDropRatePct = 0.5
        };

        controller.UpdateMetrics(metrics);

        // Assert - should not throw
        Assert.Equal(QualityLevel.Medium, controller.CurrentLevel);
    }

    [Fact]
    /// <summary>
    /// Test that controller adapts quality to Weak when RTT is high.
    /// </summary>
    public void AdaptiveQualityController_AdaptsToWeakWithHighRtt()
    {
        // Arrange
        var controller = new AdaptiveQualityController();

        // Act - High RTT should trigger downgrade to Weak
        var metrics = new NetworkMetrics
        {
            RttMs = 350.0, // Above RttCriticalThresholdMs = 300.0
            PacketLossPct = 1.0,
            JitterMs = 5.0,
            AvailableBitrateKbps = 5000.0,
            CurrentSendingBitrateKbps = 3000.0,
            EncoderLatencyMs = 20.0,
            FrameDropRatePct = 0.5
        };

        controller.UpdateMetrics(metrics);

        // Assert - should have downgraded to Weak
        // Note: With hysteresis, it may take one step down: Medium -> Weak
        // But since it's critical (350ms > 300ms), it should go to Weak
        Assert.Equal(QualityLevel.Weak, controller.CurrentLevel,
            "High RTT should trigger quality downgrade to Weak");
    }

    [Fact]
    /// <summary>
    /// Test that controller gets metrics summary.
    /// </summary>
    public void AdaptiveQualityController_GetMetricsSummary()
    {
        // Arrange
        var controller = new AdaptiveQualityController();

        // Act
        var summary = controller.GetMetricsSummary();

        // Assert
        Assert.NotNull(summary);
        Assert.Contains("Level:", summary);
    }

    [Fact]
    /// <summary>
    /// Test that QualityConfig.ForLevel returns correct configs.
    /// </summary>
    public void QualityConfig_ForLevelReturnsCorrectConfigs()
    {
        // Act & Assert
        Assert.NotNull(QualityConfig.ForLevel(QualityLevel.Weak));
        Assert.NotNull(QualityConfig.ForLevel(QualityLevel.Medium));
        Assert.NotNull(QualityConfig.ForLevel(QualityLevel.Good));
        Assert.NotNull(QualityConfig.ForLevel(QualityLevel.Excellent));

        // Verify specific configs
        var weakConfig = QualityConfig.ForLevel(QualityLevel.Weak);
        Assert.Equal(854, weakConfig.Width);
        Assert.Equal(480, weakConfig.Height);
        Assert.Equal(24, weakConfig.Fps);
        Assert.Equal(800, weakConfig.BitrateKbps);

        var excellentConfig = QualityConfig.ForLevel(QualityLevel.Excellent);
        Assert.Equal(1920, excellentConfig.Width);
        Assert.Equal(1080, excellentConfig.Height);
        Assert.Equal(60, excellentConfig.Fps);
        Assert.Equal(8000, excellentConfig.BitrateKbps);
    }
}