using System;
using UnityEngine;

/// <summary>
/// Captures steady-state CPU/GPU frame timings via Unity's FrameTimingManager
/// (supported on URP + DX12 without disabling Graphics Jobs).
/// </summary>
public class BenchmarkMetricsLogger : MonoBehaviour
{
    [Header("Benchmark Capture Settings")]
    [SerializeField] private string testLabel = "PT-01";
    [SerializeField] private float warmupSeconds = 5.0f;
    [SerializeField] private int sampleFrameCount = 300;

    private readonly FrameTiming[] _timings = new FrameTiming[1];
    private double[] _cpuSamples;
    private double[] _gpuSamples;
    private double[] _deltaMsSamples;

    private float _elapsedWarmup;
    private int _capturedCount;
    private int _zeroGpuFrames;
    private bool _finished;
    private int _skippedZeroGpuFrames;

    private void Start()
    {
        _cpuSamples = new double[sampleFrameCount];
        _gpuSamples = new double[sampleFrameCount];
        _deltaMsSamples = new double[sampleFrameCount];
    }

    private void Update()
    {
        if (_finished) return;

        // Tick CaptureFrameTimings() every frame so DX12 timestamp queries stay primed
        FrameTimingManager.CaptureFrameTimings();

        _elapsedWarmup += Time.unscaledDeltaTime;
        if (_elapsedWarmup < warmupSeconds) return;

        uint returned = FrameTimingManager.GetLatestTimings(1, _timings);
        if (returned == 0) return;

        double gpuMs = _timings[0].gpuFrameTime;
        // Reject frames whose DX12 GPU timestamp readback has not completed yet (0.0 ms)
        if (gpuMs <= 0.0)
        {
            _skippedZeroGpuFrames++;
            return;
        }

        double cpuMs = _timings[0].cpuMainThreadFrameTime > 0.0
            ? _timings[0].cpuMainThreadFrameTime
            : _timings[0].cpuFrameTime;

        _cpuSamples[_capturedCount] = cpuMs;
        _gpuSamples[_capturedCount] = gpuMs;
        _deltaMsSamples[_capturedCount] = Time.unscaledDeltaTime * 1000.0;
        _capturedCount++;

        if (_capturedCount >= sampleFrameCount)
        {
            _finished = true;
            LogSummary();
        }
    }

    private void LogSummary()
    {
        double meanCpu = ComputeMean(_cpuSamples);
        double meanGpu = ComputeMean(_gpuSamples);
        double meanFrameMs = ComputeMean(_deltaMsSamples);
        double avgFps = meanFrameMs > 0.0 ? 1000.0 / meanFrameMs : 0.0;

        Array.Sort(_cpuSamples);
        Array.Sort(_gpuSamples);
        double medianCpu = _cpuSamples[sampleFrameCount / 2];
        double medianGpu = _gpuSamples[sampleFrameCount / 2];

        Debug.Log(
            $"[Benchmark:{testLabel}] ValidFrames={sampleFrameCount} (SkippedZeroGPU={_skippedZeroGpuFrames}) | " +
            $"CPU Main Mean={meanCpu:F3} ms (Median={medianCpu:F3} ms) | " +
            $"GPU Mean={meanGpu:F3} ms (Median={medianGpu:F3} ms) | " +
            $"Wall Frame Mean={meanFrameMs:F3} ms | Avg FPS={avgFps:F1}");
    }

    private static double ComputeMean(double[] values)
    {
        double sum = 0.0;
        for (int i = 0; i < values.Length; i++) sum += values[i];
        return sum / values.Length;
    }
}