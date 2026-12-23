// SPDX-License-Identifier: GPL-2.0-or-later
// The Mac, as the side that talks to VibeCast sees it.
#pragma once
#include <stdint.h>
#ifdef __cplusplus
extern "C" {
#endif

// What the Mac offers.
int MacStart(void* memory, unsigned size, const void* rom, unsigned romSize, unsigned date);
unsigned MacNeeds(void);     // How much memory.
unsigned MacRom(void);       // How large its starting program is.
void MacTick(unsigned date); // A sixtieth of a second.
void MacSpeed(int doublings);
void MacReset(void);
int MacOff(void);
void MacKey(int key, int down);
void MacMouse(int x, int y, int down);
int MacInsert(void);         // The number of the drive, or -1 when all have a disk.
int MacHas(int drive);
void MacSize(unsigned* width, unsigned* height);
void MacPicture(uint32_t* to); // Blue first.
const uint8_t* MacSound(unsigned* count);
uint8_t* MacMemory(void);
unsigned MacMemorySize(void);

// What it asks for.
int DiskMove(int drive, int write, uint8_t* data, uint32_t at, uint32_t count);
uint32_t DiskSize(int drive);
void DiskOut(int drive);
#ifdef __cplusplus
}
#endif
