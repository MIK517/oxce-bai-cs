// The one function of the reference's RNG.h that fmopl.cpp uses, for the noise of the rhythm.
#pragma once
namespace OpenXcom
{
namespace RNG
{
inline int seedless(int min, int) { return min; }
}
}
