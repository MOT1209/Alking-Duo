// Stage C: Adaptive Quality Experiment for Alking Duo WebRTC Media Spike
// Purpose: Implement an isolated adaptive quality controller that monitors
// WebRTC metrics (RTT, packet loss, jitter) and dynamically adjusts
// encoding parameters (resolution, bitrate, FPS).

using System;
using System.Collections.Generic;
using System.Linq;

namespace AlkingDuo.Prototype.AdaptiveQuality;

/// <summary>
/// Target quality levels for screen streaming.
/// </summary>
public enum QualityLevel
{
    Weak,      // 480p, 24 fps, low bitrate
    Medium,    // 720p, 30 fps, medium bitrate
    Good,      // 1080p, 30 fps, high bitrate
    Excellent  // 1080p, 60 fps, maximum bitrate
}

/// <summary>
/// Quality configuration parameters.
/// </summary>
public class QualityConfig
{
    public QualityLevel Level { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
    public double Fps { get; set; }
    public int BitrateKbps { get; set; }

    public static QualityConfig ForLevel(QualityLevel level)
    {
        return level switch
        {
            QualityLevel.Weak => new QualityConfig
            {
                Level = QualityLevel.Weak,
                Width = 854,
                Height = 480,
                Fps = 24,
                BitrateKbps = 800
            },
            QualityLevel.Medium => new QualityConfig
            {
                Level = QualityLevel.Medium,
                Width = 1280,
                Height = 720,
                Fps = 30,
                BitrateKbps = 2000
            },
            QualityLevel.Good => new QualityConfig
            {
                Level = QualityLevel.Good,
                Width = 1920,
                Height = 1080,
                Fps = 30,
                BitrateKbps = 4000
            },
            QualityLevel.Excellent => new QualityConfig
            {
                Level = QualityLevel.Excellent,
                Width = 1920,
                Height = 1080,
                Fps = 60,
                BitrateKbps = 8000
            },
            _ => ForLevel(QualityLevel.Medium)
        };
    }
}

/// <summary>
/// Network and WebRTC performance metrics.
/// </summary>
public class NetworkMetrics
{
    public double RttMs { get; set; }           // Round trip time in milliseconds
    public double PacketLossPct { get; set; }   // Packet loss percentage (0-100)
    public double JitterMs { get; set; }        // Jitter in milliseconds
    public double AvailableBitrateKbps { get; set; } // Estimated available bitrate
    public double CurrentSendingBitrateKbps { get; set; } // Current sending bitrate
    public double EncoderLatencyMs { get; set; } // Latency introduced by encoder
    public double FrameDropRatePct { get; set; } // Frame drop rate percentage
}

/// <summary>
/// Independent Adaptive Quality Controller.
/// Monitors network metrics and determines optimal quality settings.
/// </summary>
public class AdaptiveQualityController
{
    private QualityLevel _currentLevel = QualityLevel.Medium;
    private readonly List<NetworkMetrics> _metricsHistory = new(100);
    private DateTime _lastAdaptationTime = DateTime.UtcNow;

    // Hysteresis configuration to prevent constant switching
    private readonly TimeSpan _minAdaptationInterval = TimeSpan.FromSeconds(5);
    private readonly TimeSpan _downgradeInterval = TimeSpan.FromSeconds(2); // React faster to bad conditions
    private const double RttHighThresholdMs = 150.0;
    private const double RttCriticalThresholdMs = 300.0;
    private const double PacketLossHighThresholdPct = 5.0;
    private const double PacketLossCriticalThresholdPct = 15.0;
    private const int MinHistorySamples = 3;

    // Events
    public event Action<QualityConfig>? QualityChanged;

    public QualityLevel CurrentLevel => _currentLevel;
    public QualityConfig CurrentConfig => QualityConfig.ForLevel(_currentLevel);

    /// <summary>
    /// Update network metrics and evaluate if quality should adapt.
    /// </summary>
    public void UpdateMetrics(NetworkMetrics metrics)
    {
        _metricsHistory.Add(metrics);
        if (_metricsHistory.Count > 100)
        {
            _metricsHistory.RemoveAt(0);
        }

        // Check if we should evaluate quality change
        EvaluateQualityAdaptation();
    }

    /// <summary>
    /// Evaluate metrics history and change quality level if necessary.
    /// </summary>
    private void EvaluateQualityAdaptation()
    {
        if (_metricsHistory.Count < MinHistorySamples)
            return;

        var now = DateTime.UtcNow;
        var recentMetrics = _metricsHistory.TakeLast(MinHistorySamples).ToList();

        // Calculate averages over recent samples
        double avgRtt = recentMetrics.Average(m => m.RttMs);
        double avgLoss = recentMetrics.Average(m => m.PacketLossPct);
        double avgJitter = recentMetrics.Average(m => m.JitterMs);

        // Determine target quality based on metrics
        QualityLevel targetLevel = DetermineTargetQuality(avgRtt, avgLoss, avgJitter);

        // Fast downgrade if conditions are critical
        bool isCritical = avgRtt > RttCriticalThresholdMs || avgLoss > PacketLossCriticalThresholdPct;
        TimeSpan requiredInterval = isCritical ? _downgradeInterval : _minAdaptationInterval;

        // Apply hysteresis and rate limiting
        if (targetLevel != _currentLevel && (now - _lastAdaptationTime) >= requiredInterval)
        {
            // Only step up/down by one level at a time for slow recovery
            QualityLevel newLevel;
            if (targetLevel > _currentLevel)
            {
                newLevel = _currentLevel + 1; // Step up slowly
            }
            else
            {
                newLevel = isCritical ? QualityLevel.Weak : _currentLevel - 1; // Step down
            }

            Console.WriteLine($"[AdaptiveQuality] Adapting quality: {_currentLevel} -> {newLevel}");
            Console.WriteLine($"  Metrics: RTT={avgRtt:F1}ms, Loss={avgLoss:F1}%, Jitter={avgJitter:F1}ms");

            _currentLevel = newLevel;
            _lastAdaptationTime = now;

            // Notify subscribers
            QualityChanged?.Invoke(QualityConfig.ForLevel(_currentLevel));
        }
    }

    /// <summary>
    /// Determine optimal quality level based on network conditions.
    /// </summary>
    private QualityLevel DetermineTargetQuality(double rtt, double packetLoss, double jitter)
    {
        // Severe network issues -> Weak
        if (rtt > RttHighThresholdMs || packetLoss > PacketLossHighThresholdPct)
        {
            return QualityLevel.Weak;
        }

        // Moderate network issues -> Medium
        if (rtt > 80.0 || packetLoss > 2.0 || jitter > 30.0)
        {
            return QualityLevel.Medium;
        }

        // Good network conditions -> Good
        if (rtt > 40.0 || packetLoss > 0.5 || jitter > 15.0)
        {
            return QualityLevel.Good;
        }

        // Excellent network conditions -> Excellent
        return QualityLevel.Excellent;
    }

    /// <summary>
    /// Force a specific quality level (for testing).
    /// </summary>
    public void ForceQuality(QualityLevel level)
    {
        Console.WriteLine($"[AdaptiveQuality] Forcing quality level: {level}");
        _currentLevel = level;
        _lastAdaptationTime = DateTime.UtcNow;
        QualityChanged?.Invoke(QualityConfig.ForLevel(level));
    }

    /// <summary>
    /// Get current metrics summary.
    /// </summary>
    public string GetMetricsSummary()
    {
        if (_metricsHistory.Count == 0)
            return "No metrics collected yet";

        var last = _metricsHistory.Last();
        return $"Level: {_currentLevel} | RTT: {last.RttMs:F1}ms | Loss: {last.PacketLossPct:F1}% | Jitter: {last.JitterMs:F1}ms";
    }
}