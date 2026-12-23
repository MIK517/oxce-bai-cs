#pragma once

namespace OpenXcom
{
class Timer
{
	bool _running = false;
public:
	void start() { _running = true; }
	void stop() { _running = false; }
	bool isRunning() const { return _running; }
};
}
