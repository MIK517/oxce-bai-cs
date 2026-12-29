// Drives the reference's fmopl.cpp (Phase 8 branch 5 S8) through random writes to the registers of a YM3812 and prints, as JSON, hashes of its tables and of the
// state of all its channels and slots after each write, which OplChipTests compares with the port's. tools/capture-opl-state-reference.ps1 compiles it with the reference's own
// file, which is included here since what is compared is static in it. OplChipTests.Drive does the same in the same order.
#include <cstdint>
#include <cstdio>
#include "Engine/Adlib/fmopl.cpp"

static uint32_t state;
static int next(int bound)
{
	state = state * 1103515245u + 12345u;
	return (int)((state >> 8) % (uint32_t)bound);
}

static uint64_t hash;
static void restart() { hash = 14695981039346656037ull; }
static void add(int value)
{
	for (int byte = 0; byte < 4; ++byte)
	{
		hash ^= (uint8_t)((uint32_t)value >> (8 * byte));
		hash *= 1099511628211ull;
	}
}

static void add(const OPL_SLOT& slot)
{
	add(slot.TL); add(slot.TLL); add(slot.ksl); add(slot.KSR); add(slot.ksr); add((int)slot.mul);
	add(slot.eg_typ ? 1 : 0); add(slot.ams ? 1 : 0); add(slot.vib ? 1 : 0);
	add((int)((slot.wavetable - SIN_TABLE) / SIN_ENT));
	add(slot.SL); add(slot.evsa); add(slot.evsd); add(slot.evsr);
	add((int)slot.Cnt); add((int)slot.Incr);
	add(slot.evm); add(slot.evc); add(slot.eve); add(slot.evs);
}

static void add(const FM_OPL* opl)
{
	for (int c = 0; c < opl->max_ch; ++c)
	{
		const OPL_CH& channel = opl->P_CH[c];
		add(channel.CON); add(channel.FB); add(channel.op1_out[0]); add(channel.op1_out[1]);
		add((int)channel.block_fnum); add(channel.kcode); add((int)channel.fc); add((int)channel.ksl_base); add(channel.keyon);
		add(channel.SLOT[SLOT1]); add(channel.SLOT[SLOT2]);
	}
	add(opl->rythm); add(opl->ams_table == AMS_TABLE ? 0 : 1); add(opl->vib_table == VIB_TABLE ? 0 : 1); add(opl->wavesel ? 1 : 0);
	add(opl->T[0]); add(opl->T[1]); add(opl->st[0]); add(opl->st[1]); add(opl->statusmask); add(OPLRead(const_cast<FM_OPL*>(opl), 0));
}

static int registerFor(int kind)
{
	switch (kind)
	{
	case 0: return next(256);
	case 1: return 1 + next(4);
	case 2: case 3: return 0xa0 + next(12);
	case 4: case 5: case 6: case 7: return 0xb0 + next(12);
	case 8: case 9: return 0xbd;
	case 10: return 0x20 + next(32);
	case 11: return 0x40 + next(32);
	case 12: return 0x60 + next(32);
	case 13: return 0x80 + next(32);
	case 14: return 0xc0 + next(12);
	default: return 0xe0 + next(32);
	}
}

// What a key that goes down clears, and nothing else that is compared here uses.
static void feed(FM_OPL* opl)
{
	for (int c = 0; c < opl->max_ch; ++c) { opl->P_CH[c].op1_out[0] = c + 1; opl->P_CH[c].op1_out[1] = -c - 1; }
}

static void drive(FM_OPL* opl, uint32_t seed, int steps, int pieces)
{
	state = seed;
	restart();
	feed(opl);
	OPLResetChip(opl);
	add(opl);
	printf("{\"seed\":%u,\"hashes\":[", seed);
	for (int step = 1; step <= steps; ++step)
	{
		feed(opl);
		int other = next(200);
		if (other == 0) OPLResetChip(opl);
		else if (other < 8) OPLTimerOver(opl, other & 1);
		else
		{
			int kind = next(16), at = registerFor(kind), value = next(256);
			OPLWrite(opl, 0, at);
			OPLWrite(opl, 1, value);
		}
		add(opl);
		// Some samples of every channel, a few or as many as a slow envelope needs.
		ams = AMS_TABLE[next(2 * AMS_ENT)];
		vib = VIB_TABLE[next(2 * VIB_ENT)];
		int samples = next(10) == 0 ? 1500 : next(30);
		for (int i = 0; i < samples; ++i)
			for (int c = 0; c < opl->max_ch; ++c) OPL_CALC_CH(&opl->P_CH[c]);
		add((int)OPL_CALC_SLOT(&opl->P_CH[next(opl->max_ch)].SLOT[next(2)]));
		if (step % pieces == 0) printf("%s\"%016llX\"", step == pieces ? "" : ",", (unsigned long long)hash);
	}
	printf("]}");
}

template <typename T, typename F> static void table(const char* name, const T* values, int count, F value, bool last = false)
{
	restart();
	for (int i = 0; i < count; ++i) add(value(values[i]));
	printf("\"%s\":\"%016llX\"%s", name, (unsigned long long)hash, last ? "" : ",");
}

int main()
{
	FM_OPL* opl = OPLCreate(OPL_TYPE_YM3812, 3579545, 44100);
	auto plain = [](auto value) { return (int)value; };
	printf("{\"tables\":{");
	// One more than the tables have: what the highest rate with the highest key reads.
	table("attackSteps", opl->AR_TABLE, 76, plain);
	table("decaySteps", opl->DR_TABLE, 76, plain);
	table("phaseSteps", opl->FN_TABLE, 1024, plain);
	table("keyLevels", KSL_TABLE, 8 * 16, plain);
	table("sustainLevels", SL_TABLE, 16, plain);
	table("multiples", MUL_TABLE, 16, plain);
	table("outputs", TL_TABLE, TL_MAX * 2, plain);
	table("waves", SIN_TABLE, SIN_ENT * 4, [](INT32* at) { return (int)(at - TL_TABLE); });
	table("envelopeLevels", ENV_CURVE, 2 * EG_ENT + 1, plain);
	table("tremolo", AMS_TABLE, 2 * AMS_ENT, plain);
	table("vibrato", VIB_TABLE, 2 * VIB_ENT, plain, true);
	printf("},\"tremoloStep\":%d,\"vibratoStep\":%d,\"runs\":[", opl->amsIncr, opl->vibIncr);
	for (uint32_t seed = 1; seed <= 4; ++seed)
	{
		if (seed > 1) printf(",");
		// The later runs start with what the one before left behind, but for what a reset clears.
		drive(opl, seed, 5000, 500);
	}
	printf("]}\n");
	return 0;
}
