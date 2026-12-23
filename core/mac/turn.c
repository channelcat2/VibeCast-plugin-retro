// SPDX-License-Identifier: GPL-2.0-only
// The heart of Mini vMac runs until somebody turns the Mac off. Here it runs one turn at a time.
#include "PROGMAIN.c"

int MacBegin(void) { return InitEmulation(); }

/*
	In a faster Mac all parts of a turn are faster. The original gives it
	the additional time at the end of each turn, in one piece in which the
	clocks stand still. The Mac measures its own speed in a thousandth of
	a second, and got any answer but the right one: the Sound Manager then
	says that the processor is too slow for the sounds of the later games.
	So the additional time comes in small slices.
*/
#define Slices 16

void MacRun(void)
{
	int i, j;
	ui5b more = ((ui5b)1 << SpeedValue) - 1;

	SixtiethSecondNotify();
	ICTactive &= ~ (1 << kICT_SubTick); /* the parts are counted here */
	for (i = 0; i < kNumSubTicks; ++i) {
		ui5b left = (i < kNumSubTicks - 1) ? CyclesScaledPerSubTick
			: CyclesScaledPerTick - CyclesScaledPerSubTick * (kNumSubTicks - 1);
		for (j = Slices; j > 0; --j) {
			ui5b n = left / j;
			m68k_go_nCycles_1(n);
			left -= n;
			if (0 != more) {
				ExtraTimeBeginNotify();
				m68k_go_nCycles_1(n * more);
				ExtraTimeEndNotify();
			}
		}
		SubTickNotify(i);
	}
	Mouse_EndTickNotify();
	Screen_EndTickNotify();
}
