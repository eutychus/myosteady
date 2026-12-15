namespace Myosteady.Core.Calibration;

/// <summary>
/// Estimates dominant shake frequency and jitter from a short hold-still recording.
/// Raw deltas are accumulated into a position trajectory, resampled uniformly at 125 Hz,
/// detrended, Hann-windowed, and analyzed with a 3–12 Hz DFT. The measurement is a tuning
/// aid only; it does not diagnose or measure clinical tremor severity.
/// </summary>
public sealed class TremorCalibrator
{
    public const double DurationSeconds = 5.0;
    public const double SampleRateHz = 125.0;
    public const double MinSpanSeconds = 1.5;
    public const double MinFrequencyHz = 3.0;
    public const double MaxFrequencyHz = 12.0;
    public const double FrequencyStepHz = 0.25;
    public const double MinJitterRmsPx = 0.5;
    public const int MinSamples = 100;
    public const double MaxSampleGapMs = 500.0;
    public const double MinConfidence = 0.45;
    public const double MinBandVarianceRatio = 0.25;

    private readonly List<MotionSample> _samples = [];

    public int SampleCount => _samples.Count;

    public void Add(MotionSample sample)
    {
        if (!double.IsFinite(sample.Dx) || !double.IsFinite(sample.Dy))
        {
            return;
        }

        _samples.Add(sample);
    }

    public void Reset() => _samples.Clear();

    public CalibrationResult Analyze()
    {
        if (_samples.Count < MinSamples)
        {
            return Insufficient();
        }

        var ordered = _samples.OrderBy(s => s.TimeMs).ToList();
        var t0 = ordered[0].TimeMs;
        var spanSeconds = ((double)ordered[^1].TimeMs - t0) / 1000.0;
        if (spanSeconds < MinSpanSeconds)
        {
            return Insufficient();
        }

        // Sparse or gappy captures cannot support a 3–12 Hz estimate; reject them before analysis.
        for (var i = 1; i < ordered.Count; i++)
        {
            if ((double)ordered[i].TimeMs - ordered[i - 1].TimeMs > MaxSampleGapMs)
            {
                return Insufficient();
            }
        }

        var n = (int)Math.Floor(spanSeconds * SampleRateHz) + 1;
        if (n < MinSamples)
        {
            return Insufficient();
        }

        var dt = 1.0 / SampleRateHz;
        var x = new double[n];
        var y = new double[n];
        Resample(ordered, t0, dt, x, y);

        Detrend(x);
        Detrend(y);

        var jitterSquared = 0.0;
        for (var i = 0; i < n; i++)
        {
            jitterSquared += (x[i] * x[i]) + (y[i] * y[i]);
        }

        var jitterVariance = jitterSquared / n;
        var jitterRms = Math.Sqrt(jitterVariance);
        if (jitterRms < MinJitterRmsPx)
        {
            return NoTremor(
                jitterRms,
                "Very little shake was detected. No change was suggested; you can still choose a preset manually.");
        }

        var window = new double[n];
        var windowSum = 0.0;
        for (var i = 0; i < n; i++)
        {
            window[i] = 0.5 * (1.0 - Math.Cos(2.0 * Math.PI * i / (n - 1)));
            windowSum += window[i];
        }

        var binCount = (int)Math.Round((MaxFrequencyHz - MinFrequencyHz) / FrequencyStepHz) + 1;
        var powers = new double[binCount];
        var totalBandPower = 0.0;
        var peakBin = 0;
        var peakPower = -1.0;
        for (var bin = 0; bin < binCount; bin++)
        {
            var frequency = MinFrequencyHz + (bin * FrequencyStepHz);
            var omega = 2.0 * Math.PI * frequency * dt;
            double sumXCos = 0, sumXSin = 0, sumYCos = 0, sumYSin = 0;
            for (var i = 0; i < n; i++)
            {
                var w = window[i];
                var angle = omega * i;
                var cos = Math.Cos(angle);
                var sin = Math.Sin(angle);
                sumXCos += w * x[i] * cos;
                sumXSin += w * x[i] * sin;
                sumYCos += w * y[i] * cos;
                sumYSin += w * y[i] * sin;
            }

            var scale = 2.0 / windowSum;
            var aX = sumXCos * scale;
            var bX = sumXSin * scale;
            var aY = sumYCos * scale;
            var bY = sumYSin * scale;
            var power = 0.5 * ((aX * aX) + (bX * bX) + (aY * aY) + (bY * bY));
            powers[bin] = power;
            totalBandPower += power;
            if (power > peakPower)
            {
                peakPower = power;
                peakBin = bin;
            }
        }

        if (totalBandPower <= double.Epsilon || peakPower <= 0)
        {
            return NoTremor(
                jitterRms,
                "Very little shake was detected. No change was suggested; you can still choose a preset manually.");
        }

        var confidence = Math.Clamp(peakPower / totalBandPower, 0.0, 1.0);
        var peakAtBandEdge = peakBin == 0 || peakBin == binCount - 1;
        var bandVarianceRatio = jitterVariance > 0 ? totalBandPower / jitterVariance : 0.0;

        // Require a clear, interior peak and meaningful energy in the 3–12 Hz band. Without these
        // gates, sub-band/above-band motion, random noise, and broadband signals leak into the
        // DFT bins and get reported as a confident tremor frequency.
        if (peakAtBandEdge || confidence < MinConfidence || bandVarianceRatio < MinBandVarianceRatio)
        {
            return NoTremor(
                jitterRms,
                "No clear rhythmic shake between 3 and 12 Hz was detected. Rest your hand on the mouse and try again, or choose a preset manually.");
        }

        // Reduce edge-bin bias: neighbors are included by parabolic interpolation when available.
        double refinedBin = peakBin;
        if (peakBin > 0 && peakBin < binCount - 1)
        {
            var left = Math.Log(Math.Max(powers[peakBin - 1], 1e-12));
            var center = Math.Log(Math.Max(powers[peakBin], 1e-12));
            var right = Math.Log(Math.Max(powers[peakBin + 1], 1e-12));
            var denominator = left - (2.0 * center) + right;
            if (Math.Abs(denominator) > 1e-12)
            {
                var offset = 0.5 * (left - right) / denominator;
                refinedBin += Math.Clamp(offset, -0.5, 0.5);
            }
        }

        var frequencyHz = MinFrequencyHz + (refinedBin * FrequencyStepHz);
        var strength = SuggestStrength(jitterRms);
        var presetLabel = strength switch
        {
            2 => "Feather",
            5 => "Balanced",
            8 => "Strong",
            _ => "a custom strength of 9",
        };

        return new CalibrationResult(
            CalibrationStatus.Ok,
            frequencyHz,
            jitterRms,
            confidence,
            strength,
            $"Detected about {frequencyHz:0.0} Hz shake with {jitterRms:0.0} px of jitter. Suggested start: {presetLabel}. This is a tuning aid, not a diagnosis.");
    }

    public static int SuggestStrength(double jitterRmsPx) => jitterRmsPx switch
    {
        < 1.5 => 2,
        < 4.0 => 5,
        < 8.0 => 8,
        _ => 9,
    };

    private static CalibrationResult Insufficient() => new(
        CalibrationStatus.InsufficientData,
        null,
        null,
        null,
        null,
        "Not enough motion data was recorded. Rest your hand on the mouse and try again.");

    private static CalibrationResult NoTremor(double jitterRmsPx, string message) => new(
        CalibrationStatus.NoTremorDetected,
        null,
        jitterRmsPx,
        null,
        null,
        message);

    private static void Resample(List<MotionSample> ordered, long t0, double dt, double[] x, double[] y)
    {
        var cumulativeX = new double[ordered.Count];
        var cumulativeY = new double[ordered.Count];
        var runningX = 0.0;
        var runningY = 0.0;
        for (var i = 0; i < ordered.Count; i++)
        {
            runningX += ordered[i].Dx;
            runningY += ordered[i].Dy;
            cumulativeX[i] = runningX;
            cumulativeY[i] = runningY;
        }

        var index = 0;
        for (var i = 0; i < x.Length; i++)
        {
            var targetMs = t0 + (i * dt * 1000.0);
            while (index < ordered.Count - 1 && ordered[index + 1].TimeMs <= targetMs)
            {
                index++;
            }

            if (index >= ordered.Count - 1)
            {
                x[i] = cumulativeX[^1];
                y[i] = cumulativeY[^1];
                continue;
            }

            var current = ordered[index];
            var next = ordered[index + 1];
            var span = next.TimeMs - current.TimeMs;
            var amount = span <= 0 ? 0.0 : Math.Clamp((targetMs - current.TimeMs) / span, 0.0, 1.0);
            x[i] = cumulativeX[index] + ((cumulativeX[index + 1] - cumulativeX[index]) * amount);
            y[i] = cumulativeY[index] + ((cumulativeY[index + 1] - cumulativeY[index]) * amount);
        }
    }

    private static void Detrend(double[] values)
    {
        var n = values.Length;
        var meanT = (n - 1) / 2.0;
        var meanV = 0.0;
        for (var i = 0; i < n; i++)
        {
            meanV += values[i];
        }

        meanV /= n;
        var covariance = 0.0;
        var varianceT = 0.0;
        for (var i = 0; i < n; i++)
        {
            var dt = i - meanT;
            covariance += dt * (values[i] - meanV);
            varianceT += dt * dt;
        }

        var slope = varianceT <= 0 ? 0.0 : covariance / varianceT;
        var intercept = meanV - (slope * meanT);
        for (var i = 0; i < n; i++)
        {
            values[i] -= intercept + (slope * i);
        }
    }
}
