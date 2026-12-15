namespace Myosteady.Core.Calibration;

/// <summary>A raw relative mouse motion sample. Time is a monotonic millisecond value.</summary>
public readonly record struct MotionSample(long TimeMs, double Dx, double Dy);
