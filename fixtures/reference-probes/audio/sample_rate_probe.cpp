/*
 * Synthetic OXCE compatibility probe: what the reference's own SDL.dll and SDL_mixer.dll make of a file's sample rate.
 * SPDX-License-Identifier: GPL-3.0-or-later
 */
#define SDL_MAIN_HANDLED
#include <SDL.h>
#include <SDL_mixer.h>
#undef main
#include <cstdint>
#include <iostream>
#include <stdexcept>
#include <string>
#include <vector>

namespace
{
constexpr int Frames = 4096;

void put(std::vector<unsigned char> &file, std::uint32_t value, int bytes)
{
    for (int i = 0; i < bytes; ++i) file.push_back(static_cast<unsigned char>(value >> (8 * i)));
}

void put(std::vector<unsigned char> &file, const char *text)
{
    for (; *text != 0; ++text) file.push_back(static_cast<unsigned char>(*text));
}

std::vector<unsigned char> wave(int rate, int channels)
{
    const std::uint32_t size = static_cast<std::uint32_t>(Frames * channels * 2);
    std::vector<unsigned char> file;
    put(file, "RIFF"); put(file, 36 + size, 4);
    put(file, "WAVEfmt "); put(file, 16, 4);
    put(file, 1, 2); put(file, static_cast<std::uint32_t>(channels), 2);
    put(file, static_cast<std::uint32_t>(rate), 4); put(file, static_cast<std::uint32_t>(rate * channels * 2), 4);
    put(file, static_cast<std::uint32_t>(channels * 2), 2); put(file, 16, 2);
    put(file, "data"); put(file, size, 4);
    for (int i = 0; i < Frames * channels; ++i) put(file, 1000, 2);
    return file;
}
}

int main(int, char **)
{
    try
    {
        static char audioDriver[] = "SDL_AUDIODRIVER=dummy";
        if (SDL_putenv(audioDriver) != 0) throw std::runtime_error("could not select dummy audio driver");
        // The last ones lie on both sides of a comparison in hundreds.
        const int rates[] = {96000, 48000, 47999, 44100, 44099, 36000, 32000, 24000, 22100, 22099, 22050, 16000, 12000, 11025, 8000};
        const int outputs[] = {11025, 22050, 44100, 48000};
        bool first = true;
        std::cout << "{\"frames\":" << Frames << ",\"rows\":[";
        for (const int output : outputs)
        {
            if (Mix_OpenAudio(output, AUDIO_S16LSB, 2, 1024) != 0) throw std::runtime_error(Mix_GetError());
            for (const int rate : rates)
                for (int channels = 1; channels <= 2; ++channels)
                {
                    SDL_AudioCVT cvt;
                    if (SDL_BuildAudioCVT(&cvt, AUDIO_S16LSB, static_cast<Uint8>(channels), rate, AUDIO_S16LSB, 2, output) < 0)
                        throw std::runtime_error(SDL_GetError());
                    auto file = wave(rate, channels);
                    Mix_Chunk *chunk = Mix_LoadWAV_RW(SDL_RWFromConstMem(file.data(), static_cast<int>(file.size())), 1);
                    if (chunk == nullptr) throw std::runtime_error(Mix_GetError());
                    std::cout << (first ? "" : ",") << "{\"output\":" << output << ",\"rate\":" << rate << ",\"channels\":" << channels
                        << ",\"lengthRatio\":" << cvt.len_ratio << ",\"soundFrames\":" << chunk->alen / 4 << "}";
                    first = false;
                    Mix_FreeChunk(chunk);
                }
            Mix_CloseAudio();
        }
        std::cout << "]}\n";
        return 0;
    }
    catch (const std::exception &error)
    {
        std::cerr << error.what() << '\n';
        return 1;
    }
}
