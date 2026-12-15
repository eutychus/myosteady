# Datasets and machine-learning roadmap

**Bottom line:** there is no public dataset of high-rate relative mouse movement from people with clinician-confirmed tremor. Shipping a learned stabilizer in v0.1.0 would be unsupported. Myosteady therefore ships deterministic, auditable filters and a local calibration estimator, and uses synthetic tremor plus open proxy datasets for evaluation. ML is a later, gated research track.

Full citations are in [reports/Tremor assistive mouse software.md](../reports/Tremor%20assistive%20mouse%20software.md) and [research_notes/Tremor assistive mouse software/datasets-ml.md](../research_notes/Tremor%20assistive%20mouse%20software/datasets-ml.md).

## What exists (and what it can support)

| Resource | Modality / size | License / access | What it can support | Why it cannot validate cursor stabilization |
|---|---|---|---|---|
| **Input Accessibility** (Findlater & Zhang, ASSETS 2020) — [GitHub](https://github.com/leahkf/mouseandtouchinput) | Raw event-level mouse/touch traces with ms timestamps, 4 tasks; 735 participants (414 desktop), 71 self-report tremor difficulty / 64 desktop | **CC BY 4.0**, public | Clean pointing trajectories; tracing how filters affect self-reported tremor traces; realistic task shapes | Self-report labels, no clinician severity/frequency, event-driven browser rates, not a stabilized benchmark |
| **ALAMEDA PD tremor** — [Zenodo features](https://zenodo.org/records/10782573), [raw](https://zenodo.org/records/15769959) | Wrist accelerometer 100 Hz; 4,151 labeled 20.48 s windows; 11 PD participants; rest/postural/kinetic/constancy labels | **CC BY 4.0**, public | Frequency priors, window-level tremor detection, synthetic generator calibration | Wrist motion ≠ mouse; no ET/controls; no cursor/task outcomes |
| **ET accelerometry 2026** — [Zenodo](https://zenodo.org/records/19130599) | Dorsal-hand accelerometer 5 kHz, rest/posture, 29 ET patients (58 hands) | **CC BY 4.0**, public | Essential-tremor waveform/frequency priors and synthetic tremor tests | No computer task, no mouse, no kinetic/intention labels |
| **TremorDB** — [PhysioNet](https://physionet.org/content/tremordb/1.0.0/) | Laser finger velocity 100 Hz, ~101 recordings, 16 PD patients across DBS/medication states | **ODC-By 1.0**, direct | PD rest-tremor waveform/frequency priors | PD rest tremor only, no mouse |
| **van der Linden et al. 2023** — [OSF](https://doi.org/10.17605/OSF.IO/MP5HA) | 860 rest/posture trials, 41 ET/PD patients, clinician severity 0–4, 100 Hz/2.5 kHz | **CC BY-SA 4.0**, public | Severity estimation methodology; amplitude distributions | Share-alike applies to adapted data; no kinetic task or mouse |
| **RobustPDx** — [paper](https://www.nature.com/articles/s41597-026-08118-x), [Figshare](https://doi.org/10.6084/m9.figshare.32099416) | Mouse tracing (line/sine/spiral), 261 self-reported participants, cursor sampled ~2 Hz | Figshare license field unclear in Dec 2026 | Coarse tracing deviation analysis | 2 Hz aliases the 4–12 Hz tremor band; self-report; license unclear for redistribution |
| **PADS** — [PhysioNet](https://www.physionet.org/content/parkinsons-disease-smartwatch/1.0.0/) | Smartwatch accelerometer + gyroscope 100 Hz, 469 participants, PD vs differential diagnoses | **CC BY-NC-SA 4.0** | Diagnostic/severity research | Non-commercial + share-alike; not for bundling in a permissive product; no mouse |
| **White & Horvitz 2019** — [npj Digital Medicine](https://www.nature.com/articles/s41746-019-0171-4) | >19M Bing users; cursor logged every 10 px | Private, not released | Evidence that cursor tremor signatures exist (73.1% of self-reported tremor vs 3.4% controls in target-selection validation) | Proprietary, spatially sampled, not diagnostic, not available for training |
| **Numbers from published ML** | PADS movement models ~79% balanced accuracy PD vs healthy; Parkinson@Home 3–7 Hz logistic regression sensitivity 0.61 / specificity 0.97; RobustPDx trace-image F1 ~0.90 | Papers/code as cited | Feature design ideas; baseline comparisons | These classify people or traces, not stabilize cursors. No clinical cursor filter has been validated. |

**Not suitable as shipped dependencies:** PADS (NC-SA), RobustPDx (license unresolved), mPower (credentialed DUA), Tyndall/Oxford records (metadata-only or request-only), datasets with no explicit license. Do not bundle raw clinical data in this repository.

## What v0.1.0 does instead

1. **Synthetic generator** (`src/Myosteady.Core/Simulation/TremorSynthetic.cs`) produces reproducible hold-still, pointing, and step scenarios with 3–12 Hz narrowband tremor, noise, and integer quantization. The benchmark table is in [benchmarks.md](benchmarks.md). These are generated signals, not people.
2. **Deterministic calibration** (`TremorCalibrator`) estimates 3–12 Hz peak frequency (0.25 Hz DFT grid + parabolic interpolation), detrended jitter RMS, and confidence using only in-memory samples. It suggests a starting preset and makes no diagnostic claim.
3. **No shipped ML model.** A learned velocity denoiser (Mack 2018) has only been tested in a single-user, single-axis 6 Hz simulation and integrates predicted velocity, risking drift. N-euro shows small motion predictors can run under 1 ms, but it predicts 50 ms ahead, was not trained on pathological tremor, and degrades out of distribution.

## Gated roadmap

### Stage A — Offline synthetic + Input Accessibility evaluation (next)

- Add an optional trace loader for a simple CSV/JSON schema (`t_ms`, `x`, `y` or `dx`, `dy`) and a documented converter for Input Accessibility raw traces (CC BY 4.0; fetch in a local script, do not commit raw data).
- Evaluate candidate filters with realistic trajectories at 30–1000 Hz event rates, irregular intervals, and self-reported tremor sessions; report **tremor-band power attenuation, tracking/path error vs clean path, step latency, and false-movement suppression separately**.
- Publish reproduction scripts and keep synthetic results prominent. No claims about clinical benefit.

### Stage B — Optional classical adaptive cancellation (WFLC/FLC)

WFLC/FLC is a stronger classical alternative than a fixed notch: it tracks one dominant tremor frequency and subtracts it with near-zero phase. Risks: it can lock onto deliberate rhythmic motion (drawing circles, scrolling), needs high-pass/band-limit prefiltering, frequency clamping, confidence gating, and a bias weight. Ship only as an opt-in calibrated mode after it beats a tuned One Euro filter on the same users in attenuation/tracking/lag without harming throughput.

### Stage C — Consented raw-mouse data partnership

Only a consent-based study can answer whether any algorithm improves real target acquisition and reduces misclicks. Minimum capture: synchronized relative mouse deltas at **≥125 Hz** (prefer 500–1000 Hz raw counts when available), Windows pointer speed/acceleration/DPI, device class, timestamps, button/wheel events, task labels (hold-still, target tracking/Fitts, drawing, drag, scroll), and — for offline labels only — clinician diagnosis/severity (ET/PD/MS/other), tremor frequency from an external sensor, medication state, sleep/stress context. Mouse traces plus health data are sensitive behavioral biometrics; plan consent, de-identification, storage, retention, IRB/ethics review, and an open or controlled-access license before collecting. Do not log real-world cursor traces by default in the app.

### Stage D — ML only if it earns its place

Lowest-risk first roles:

1. **Frequency/confidence estimator** that sets or validates a classical filter (not generating motion). Could be trained offline on open IMU datasets and evaluated on device streams; fallback self-test on synthetic traces.
2. **Intent/strength gate** that only adjusts filter cutoff/β from speed, curvature, and click context; clamp changes and never predict cursor position.
3. **Tiny per-user correction model** (≤ a few thousand parameters, ≤1 ms CPU, fixed input window such as 300 ms) trained only after paired clean/tremor data from a tracking task exist. Must be clamped, deterministic, offline, and bypassable. No transformer is justified for v0.1x latency/data budgets; no runtime ONNX dependency without a clear win and accessibility/safety review.

Promotion criteria before any ML model ships: beats tuned One Euro (and WFLC if present) on held-out **users** and **devices**; improves task-based outcomes (Fitts throughput, path efficiency, endpoint error, misclicks/failed drags), not just waveform smoothness; adds ≤1 ms typical inference and no more than ~one display frame (~16–20 ms) at fast movement; no increase in harmful false movements; works with a safe bypass; documented model card, training data provenance, license, and limitations. If it cannot be evaluated on people, it stays a research experiment and is not advertised as a stabilizer.

## What not to claim

- Do not call calibration a diagnosis, severity score, or medical assessment.
- Do not quote synthetic dB attenuation as “tremor removed” for users.
- Do not imply PADS/ALAMEDA/TremorDB validate Myosteady’s cursor filters.
- Do not collect or transmit raw cursor or health data without explicit consent and governance.
