// Plays tracks with the reference's adlplayer.cpp on its own fmopl.cpp (Phase 8 branch 5 S10) and prints, as JSON, hashes of the state of both chips after each tick, which AdlibPlayerTests compares with
// the port's. Without an argument the tracks are made up here and printed too; with the path of a CAT file they are its entries, whose bytes are not printed.
// tools/capture-adlib-player-reference.ps1 compiles it with the reference's own files, which are included here since what is compared is static in them.
#define main opl_state_main
#include "opl_state_probe.cpp"
#undef main
#define slot_array player_slot_array
#include "Engine/Adlib/adlplayer.cpp"
#include <cstring>
#include <string>
#include <vector>

typedef std::vector<unsigned char> Bytes;

// A game that has played nothing yet.
static void forget()
{
	for (FM_OPL*& chip : opl)
	{
		if (chip) OPLDestroy(chip);
		chip = OPLCreate(OPL_TYPE_YM3812, 3579545, 44100);
	}
	memset(adlib_channels, 0, sizeof(adlib_channels));
	memset(instruments, 0, sizeof(instruments));
	memset(iFMReg, 0, sizeof(iFMReg));
	memset(iTweakedFMReg, 0, sizeof(iTweakedFMReg));
	adl_gv_master_music_volume = adl_gv_tmp_music_volume = 127;
}

static void start(Bytes& track, float normalization)
{
	func_setup_music(track.data(), (int)track.size());
	func_set_music_volume(127 * normalization);
}

// Ticks with some samples behind each; a track that is over starts again, on chips that still sound. The state is taken after every "every" ticks.
static void run(Bytes& track, float normalization, int ticks, int every, int pieces)
{
	forget();
	restart();
	start(track, normalization);
	add(opl[0]);
	add(opl[1]);
	int starts = 1;
	printf("\"hashes\":[");
	for (int tick = 1; tick <= ticks; ++tick)
	{
		if (!func_is_music_playing()) { start(track, normalization); ++starts; }
		func_play_tick();
		for (int i = 0; i < 5; ++i)
			for (FM_OPL* chip : opl)
			{
				INT16 sample;
				YM3812UpdateOne(chip, &sample, 1, 2, 1.0f);
				add(outd[0]);
			}
		if (tick % every == 0) { add(opl[0]); add(opl[1]); }
		if (tick % pieces == 0) printf("%s\"%016llX\"", tick == pieces ? "" : ",", (unsigned long long)hash);
	}
	printf("],\"starts\":%d", starts);
}

static void number(Bytes& to, int value)
{
	if (value >= 128) to.push_back((unsigned char)(0x80 | value >> 7));
	to.push_back((unsigned char)(value & 127));
}

static void wait(Bytes& to) { number(to, next(3) == 0 ? 0 : next(12) == 0 ? next(400) : next(20)); }

// Random commands, all of which the reference reads inside the track and its tables: notes from 2 on, as a lower one has no step to be bent down by.
static void commands(Bytes& to, int count, int samples, int subtracks)
{
	int last = 0;
	auto command = [&](int value) { if (value != last || next(2) == 0) to.push_back((unsigned char)value); last = value; };
	command(0xc0); to.push_back((unsigned char)next(samples)); wait(to);
	command(0xb0); to.push_back(7); to.push_back((unsigned char)(60 + next(68))); wait(to);
	std::vector<int> notes;
	for (int i = 0; i < count; ++i)
	{
		int kind = next(26), channel = next(16);
		if (kind < 11)
		{
			int note = next(6) == 0 ? 2 + next(107) : 30 + next(50);
			notes.push_back(note);
			command(0x90 + channel); to.push_back((unsigned char)note); to.push_back((unsigned char)(next(40) == 0 ? 0 : 1 + next(next(8) == 0 ? 255 : 127)));
		}
		else if (kind < 17)
		{
			if (notes.empty()) continue;
			int at = next((int)notes.size());
			command(next(2) == 0 ? 0x80 : 0x90); to.push_back((unsigned char)notes[at]); to.push_back(last == 0x80 ? (unsigned char)next(256) : 0);
			notes.erase(notes.begin() + at);
		}
		else if (kind < 19) { command(0xe0); to.push_back((unsigned char)next(next(4) == 0 ? 128 : 33)); }
		else if (kind == 19) { command(0xc0); to.push_back((unsigned char)next(samples)); }
		else if (kind == 20 || kind > 23)
		{
			static const int controls[] = { 0, 7, 7, 0x7e, 0x7e, 0x7f, 1, 0x40 };
			int control = controls[next(8)];
			command(0xb0); to.push_back((unsigned char)control); to.push_back((unsigned char)(control == 0x7e ? 1 + next(16) : next(control == 0 ? next(4) * 50 + 1 : 256)));
		}
		else if (kind == 21 && subtracks != 0) { to.push_back(0xfe); to.push_back((unsigned char)next(subtracks)); }
		// A return from nowhere, two commands in a row and one that means nothing.
		else if (kind == 22) { int other = next(3); if (other == 0) to.push_back(0xfd); else if (other == 1) { to.push_back(0x90); to.push_back(0x95); last = 0x90; } else { command(0xa0); to.push_back((unsigned char)next(128)); } }
		else continue;
		wait(to);
	}
}

static void part(Bytes& to, const Bytes& body, int second, int third)
{
	int length = (int)body.size() + 4;
	to.push_back((unsigned char)length); to.push_back((unsigned char)(length >> 8)); to.push_back((unsigned char)second); to.push_back((unsigned char)third);
	to.insert(to.end(), body.begin(), body.end());
}

static Bytes make(uint32_t seed, bool titled, bool loops)
{
	state = seed;
	Bytes track;
	if (titled) { int length = next(20); track.push_back((unsigned char)length); while (length-- > 0) track.push_back((unsigned char)('A' + next(26))); }
	track.push_back((unsigned char)(100 + next(100)));
	int samples = 6 + next(6);
	track.push_back((unsigned char)samples);
	for (int i = 0; i < samples * 24; ++i) track.push_back((unsigned char)next(256));
	int subtracks = 4;
	track.push_back((unsigned char)subtracks);
	for (int i = 0; i < subtracks; ++i)
	{
		Bytes body;
		wait(body);
		commands(body, 6, samples, 0);
		body.push_back(0xfd);
		part(track, body, 0, 0);
	}
	int count = titled ? 9 : 16;
	track.push_back((unsigned char)count);
	for (int i = 0; i < count; ++i)
	{
		Bytes body;
		// Beyond the last instrument a number counts as the last one.
		if (titled) body.push_back((unsigned char)(i == 8 ? 40 : i * 2 % 15));
		wait(body);
		commands(body, 45, samples, subtracks);
		if (i == 0 && loops) { body.push_back(0xa0); body.push_back(1); number(body, 300); body.push_back(0xc0); body.push_back(0x7e); number(body, 1); }
		if (i == 0 && !loops) body.push_back(0xff);
		// The others wait long enough for the first one's end.
		else if (i != 0) { body.push_back(0xa0); body.push_back(1); body.insert(body.end(), { 0x87, 0xff, 0xff, 0x7f }); }
		part(track, body, 0, 0);
	}
	return track;
}

int main(int count, char** arguments)
{
	OpenXcom::RNG::draw = next;
	printf("{\"tracks\":[");
	if (count == 1)
	{
		static const float volumes[] = { 0.76f, 1.0f, 1.19f, 0.3f, 2.5f, 1.0f };
		for (int i = 0; i < 6; ++i)
		{
			Bytes track = make(i + 1, i % 2 == 0, i % 3 == 0);
			printf("%s{\"bytes\":\"", i == 0 ? "" : ",");
			for (unsigned char byte : track) printf("%02X", byte);
			printf("\",\"normalization\":%g,", volumes[i]);
			run(track, volumes[i], 6000, 1, 500);
			printf("}");
		}
	}
	else
	{
		FILE* file = fopen(arguments[1], "rb");
		Bytes data(1 << 20);
		size_t size = fread(data.data(), 1, data.size(), file);
		fclose(file);
		auto offset = [&](size_t i) { uint32_t value; memcpy(&value, &data[i * 8], 4); return (size_t)value; };
		size_t entries = offset(0) / 8;
		for (size_t i = 0; i < entries; ++i)
		{
			Bytes track(data.begin() + offset(i), data.begin() + (i + 1 < entries ? offset(i + 1) : size));
			printf("%s{", i == 0 ? "" : ",");
			run(track, 1.0f, 17000, 50, 17000);
			printf("}");
		}
	}
	printf("]}\n");
	return 0;
}
