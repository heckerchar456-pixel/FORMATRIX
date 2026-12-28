#include "LiteScore.h"
#ifdef OPENSV_LITE
#include <algorithm>
#include <cmath>
#include <stdexcept>
#include <string>
#include <vector>

namespace sv::synthesis::lite
{
namespace
{
bool isSilence(const std::string& s) { return s == "sil" || s == "pau" || s == "br"; }
// Nucleus heuristic over the phone sets Lite voices ship (romaji, ARPAbet, X-SAMPA): vowels start with a/e/i/o/u/@; N is the moraic nasal.
bool isNucleus(const std::string& s)
{
    if (s.empty() || isSilence(s)) return false;
    if (s == "N") return true;
    return std::string("aeiou@").find(s[0]) != std::string::npos;
}
constexpr double maxConsonant = 0.07;
} // namespace

void predictDurations(const juce::var& request, juce::DynamicObject& response)
{
    const auto* notes = request["notes"].getArray();
    if (!notes || notes->isEmpty()) throw std::runtime_error("Expected 1..10000 notes");
    juce::Array<juce::var> out;
    int index = 0;
    for (const auto& note : *notes)
    {
        const auto language = note["language"].toString();
        const double total = static_cast<double>(note["duration"]);
        const auto* raw = note["phones"].getArray();
        if (!raw || raw->isEmpty() || !(total > 0)) throw std::runtime_error("Invalid note duration or phonemes");
        std::vector<std::string> phones;
        for (const auto& p : *raw) phones.push_back(p.toString().toStdString());
        std::vector<double> d(phones.size(), 0.0);
        std::size_t nuclei = 0;
        for (const auto& p : phones) nuclei += isNucleus(p) ? 1 : 0;
        if (nuclei == 0)
        {
            std::fill(d.begin(), d.end(), total / static_cast<double>(phones.size()));
        }
        else
        {
            const std::size_t consonants = phones.size() - nuclei;
            const double each = consonants == 0 ? 0.0 : std::min(maxConsonant, total * 0.4 / static_cast<double>(consonants));
            const double vowel = (total - each * static_cast<double>(consonants)) / static_cast<double>(nuclei);
            for (std::size_t i = 0; i < phones.size(); ++i) d[i] = isNucleus(phones[i]) ? vowel : each;
        }
        for (std::size_t i = 0; i < phones.size(); ++i)
        {
            auto* item = new juce::DynamicObject();
            item->setProperty("language", language);
            item->setProperty("symbol", juce::String(phones[i]));
            item->setProperty("note", index);
            item->setProperty("duration", d[i]);
            out.add(juce::var(item));
        }
        ++index;
    }
    response.setProperty("phones", out);
}

void predictPitch(const juce::var& request, juce::DynamicObject& response)
{
    const auto* notes = request["notes"].getArray();
    if (!notes || notes->isEmpty()) throw std::runtime_error("Expected 1..10000 notes");
    constexpr double context = 0.5, frame = 0.005;
    double total = 2 * context;
    for (const auto& n : *notes) total += static_cast<double>(n["duration"]);
    const int count = static_cast<int>(std::ceil(total / frame)) + 4;
    juce::Array<juce::var> pitch, zeros;
    std::size_t note = 0;
    double noteEnd = context + static_cast<double>((*notes)[0]["duration"]);
    for (int i = 0; i < count; ++i)
    {
        const double t = i * frame;
        while (t >= noteEnd && note + 1 < notes->size())
        {
            ++note;
            noteEnd += static_cast<double>((*notes)[static_cast<int>(note)]["duration"]);
        }
        const double tone = t < context ? static_cast<double>((*notes)[0]["tone"]) : static_cast<double>((*notes)[static_cast<int>(note)]["tone"]);
        pitch.add(tone);
    }
    for (std::size_t i = 0; i < notes->size(); ++i) zeros.add(0.0);
    response.setProperty("pitch", pitch);
    response.setProperty("intonation", zeros);
    response.setProperty("rapTone", zeros);
    response.setProperty("frameMs", frame * 1000.0);
    response.setProperty("leadingMs", context * 1000.0);
}
} // namespace sv::synthesis::lite
#endif
