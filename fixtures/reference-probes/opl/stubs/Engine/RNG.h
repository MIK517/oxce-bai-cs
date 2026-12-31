// The one function of the reference's RNG.h that fmopl.cpp uses, for the noise of the rhythm. The probe gives the draws.
#pragma once
namespace OpenXcom
{
namespace RNG
{
inline int (*draw)(int count) = nullptr;
inline int seedless(int min, int max) { return min + draw(max - min + 1); }
}
}
