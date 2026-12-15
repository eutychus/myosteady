namespace Myosteady.Core.Calibration;

public enum CalibrationStatus
{
    Ok,
    InsufficientData,
    NoTremorDetected,
}

/// <summary>Result of a hold-still measurement. This is an aid, not a diagnosis.</summary>
public sealed record CalibrationResult(
    CalibrationStatus Status,
    double? FrequencyHz,
    double? JitterRmsPx,
    double? Confidence,
    int? SuggestedStrength,
    string Message);
