#pragma once
// OPENSV-LITE: rule-based replacements for the duration and pitch models that Lite voicebanks use
// in a generation OpenSV does not implement. Compiled only with OPENSV_LITE.
#ifdef OPENSV_LITE
#include <juce_core/juce_core.h>

namespace sv::synthesis::lite
{
// Request/response shapes are the same as the "duration" and "pitch" operations of the native API.
void predictDurations(const juce::var& request, juce::DynamicObject& response);
void predictPitch(const juce::var& request, juce::DynamicObject& response);
} // namespace sv::synthesis::lite
#endif
