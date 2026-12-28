#include "LiteVocoder.h"
#ifdef OPENSV_LITE
#include <juce_dsp/juce_dsp.h>

#include <algorithm>
#include <cmath>
#include <random>

namespace sv::synthesis
{
namespace
{
constexpr double nyquist = 24000.0;
constexpr int specBands = 64;
constexpr int maxHarmonics = 120;
constexpr double apEdges[6] = {0, 1000, 3000, 6000, 10000, 24000};
constexpr int fftOrder = 10;
constexpr int fftSize = 1 << fftOrder;

double mel(double f) { return 2595.0 * std::log10(1.0 + f / 700.0); }
double imel(double m) { return 700.0 * (std::pow(10.0, m / 2595.0) - 1.0); }

// Linear interpolation of the log spectrum, clamped at both ends (numpy.interp).
double logEnvelope(const std::vector<double>& centers, const float* logSpec, double f)
{
    if (f <= centers.front()) return logSpec[0];
    if (f >= centers.back()) return logSpec[specBands - 1];
    const auto upper = std::upper_bound(centers.begin(), centers.end(), f);
    const auto i = static_cast<std::size_t>(upper - centers.begin());
    const double t = (f - centers[i - 1]) / (centers[i] - centers[i - 1]);
    return logSpec[i - 1] + (logSpec[i] - logSpec[i - 1]) * t;
}

double aperiodicity(const float* ap, double f)
{
    for (int b = 0; b < 5; ++b)
        if (f >= apEdges[b] && f < apEdges[b + 1]) return std::clamp(static_cast<double>(ap[b]), 0.0, 1.0);
    return 1.0;
}
} // namespace

juce::Result LiteVocoder::run(const DnniTensor& frames, NeuralVocoderOutput& output, const std::function<bool()>& shouldCancel)
try
{
    if (frames.channels != channelCount) return juce::Result::fail("OPENSV-LITE: unexpected acoustic channel count " + juce::String(static_cast<int>(frames.channels)));
    const std::size_t n = frames.frames;
    if (n == 0) return juce::Result::fail("OPENSV-LITE: no acoustic frames");
    const std::size_t total = n * hop;
    auto frame = [&](std::size_t i) { return frames.values.data() + std::min(i, n - 1) * channelCount; };

    std::vector<double> centers(specBands);
    for (int i = 0; i < specBands; ++i) centers[static_cast<std::size_t>(i)] = imel((i + 0.5) / specBands * mel(nyquist));

    float minF0 = 1e9f;
    for (std::size_t i = 0; i < n; ++i) minF0 = std::min(minF0, frame(i)[1]);
    const int harmonics = std::min(maxHarmonics, static_cast<int>(nyquist / std::max<double>(minF0, 50.0)));

    // Per-frame harmonic amplitudes (spectral envelope * (1 - aperiodicity) * voiced flag).
    std::vector<float> amps(n * static_cast<std::size_t>(harmonics + 1), 0.0f);
    for (std::size_t i = 0; i < n; ++i)
    {
        const float* f = frame(i);
        if (!(f[0] > 0.5f)) continue;
        for (int h = 1; h <= harmonics; ++h)
        {
            const double fh = h * static_cast<double>(f[1]);
            if (fh >= nyquist - 500.0) break;
            amps[i * static_cast<std::size_t>(harmonics + 1) + static_cast<std::size_t>(h)] = static_cast<float>(std::exp(logEnvelope(centers, f + 3, fh)) * (1.0 - aperiodicity(f + 67, fh)));
        }
    }

    std::vector<double> out(total + static_cast<std::size_t>(fftSize), 0.0);
    double phase = 0.0;
    for (std::size_t i = 0; i < n; ++i)
    {
        if (shouldCancel && (i & 63) == 0 && shouldCancel()) return juce::Result::fail("Cancelled");
        const double f0a = frame(i)[1], f0b = frame(i + 1)[1];
        const double dphi = 2.0 * M_PI * 0.5 * (f0a + f0b) / sampleRate;
        const float* a0 = &amps[i * static_cast<std::size_t>(harmonics + 1)];
        const float* a1 = &amps[std::min(i + 1, n - 1) * static_cast<std::size_t>(harmonics + 1)];
        double* dst = out.data() + i * hop + fftSize / 2;
        for (int h = 1; h <= harmonics; ++h)
        {
            const double x0 = a0[h], x1 = a1[h];
            if (x0 == 0.0 && x1 == 0.0) continue;
            double s = std::sin(h * phase), c = std::cos(h * phase);
            const double sd = std::sin(h * dphi), cd = std::cos(h * dphi);
            for (std::size_t k = 0; k < hop; ++k)
            {
                dst[k] += (x0 + (x1 - x0) * (static_cast<double>(k) / hop)) * s;
                const double ns = s * cd + c * sd;
                c = c * cd - s * sd;
                s = ns;
            }
        }
        phase = std::fmod(phase + dphi * hop, 2.0 * M_PI);
    }

    // Noise: spectrum shaped by envelope * sqrt(aperiodicity), one windowed grain per frame.
    juce::dsp::FFT fft(fftOrder);
    std::vector<float> window(fftSize);
    double window2 = 0.0;
    for (int i = 0; i < fftSize; ++i)
    {
        window[static_cast<std::size_t>(i)] = static_cast<float>(0.5 - 0.5 * std::cos(2.0 * M_PI * i / (fftSize - 1)));
        window2 += static_cast<double>(window[static_cast<std::size_t>(i)]) * window[static_cast<std::size_t>(i)];
    }
    std::mt19937 rng(1);
    std::normal_distribution<float> gauss(0.0f, static_cast<float>(std::sqrt(window2 / 2.0)));
    std::vector<float> buffer(static_cast<std::size_t>(fftSize) * 2);
    std::vector<double> shape(fftSize / 2 + 1);
    for (std::size_t i = 0; i < n; ++i)
    {
        if (shouldCancel && (i & 63) == 0 && shouldCancel()) return juce::Result::fail("Cancelled");
        const float* f = frame(i);
        for (int k = 0; k <= fftSize / 2; ++k)
        {
            const double freq = k * sampleRate / fftSize;
            shape[static_cast<std::size_t>(k)] = std::exp(logEnvelope(centers, f + 3, freq)) * std::sqrt(aperiodicity(f + 67, freq));
        }
        std::fill(buffer.begin(), buffer.end(), 0.0f);
        for (int k = 0; k <= fftSize / 2; ++k)
        {
            const auto g = static_cast<float>(shape[static_cast<std::size_t>(k)]);
            buffer[static_cast<std::size_t>(2 * k)] = gauss(rng) * g;
            buffer[static_cast<std::size_t>(2 * k + 1)] = (k == 0 || k == fftSize / 2) ? 0.0f : gauss(rng) * g;
        }
        fft.performRealOnlyInverseTransform(buffer.data());
        double* dst = out.data() + i * hop;
        for (int k = 0; k < fftSize; ++k) dst[k] += 0.35 * buffer[static_cast<std::size_t>(k)] * window[static_cast<std::size_t>(k)];
    }

    // The grains were centred on fftSize/2 in the reference implementation.
    NeuralVocoderOutput candidate;
    candidate.sampleRate = sampleRate;
    candidate.hopSamples = hop;
    candidate.samples.resize(total);
    double peak = 1e-12;
    for (std::size_t i = 0; i < total; ++i) peak = std::max(peak, std::abs(out[i + fftSize / 2]));
    for (std::size_t i = 0; i < total; ++i) candidate.samples[i] = static_cast<float>(out[i + fftSize / 2] / peak * 0.8);
    output = std::move(candidate);
    return juce::Result::ok();
}
catch (const std::bad_alloc&)
{
    return juce::Result::fail("OPENSV-LITE: insufficient memory");
}
} // namespace sv::synthesis
#endif
