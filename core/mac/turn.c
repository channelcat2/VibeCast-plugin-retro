// SPDX-License-Identifier: GPL-2.0-only
// The heart of Mini vMac runs until somebody turns the Mac off. Here it runs one turn at a time.
#include "PROGMAIN.c"

int MacBegin(void) { return InitEmulation(); }
void MacRun(void) { DoEmulateOneTick(); DoEmulateExtraTime(); }
