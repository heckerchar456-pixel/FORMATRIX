#pragma once
// OPENSV-LITE: classical harmonic+noise vocoder for voices whose configuration has no neural vocoder
// (Lite voicebanks). Only compiled into the opensv_lite library (OPENSV_LITE=1).
#ifdef OPENSV_LITE
#include "DnniInference.h"
#include "NeuralVocoder.h"

#include <juce_core/juce_core.h>
#include <functional>

namespace sv::synthesis
{
class LiteVocoder
{
public:
    static constexpr std::size_t channelCount = 72; // voiced, f0, gain?, 64 log-spectrum, 5 band aperiodicity
    static constexpr double sampleRate = 48000.0;
    static constexpr std::size_t hop = 240;
    [[nodiscard]] static juce::Result run(const DnniTensor& frames, NeuralVocoderOutput& output, const std::function<bool()>& shouldCancel = {});
};
} // namespace sv::synthesis
#endif
