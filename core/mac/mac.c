// SPDX-License-Identifier: GPL-2.0-only
// What Mini vMac wants from the computer it runs on. It has a file like this one for each kind of computer; this one is for a library.
// The parts that are the same everywhere come from its COMOSGLU.h.
#include "CNFGRAPI.h"
#include "SYSDEPNS.h"
#include "ENDIANAC.h"
#include "MYOSGLUE.h"
#include "STRCONST.h"
#include "EMCONFIG.h"
#include <string.h>
#include "mac.h"

GLOBALOSGLUPROC MyMoveBytes(anyp srcPtr, anyp destPtr, si5b byteCount) { memmove(destPtr, srcPtr, byteCount); }

#include "COMOSGLU.h"
#include "PROGMAIN.h"

#define Sounds 4096
LOCALVAR ui3b heard[Sounds];
LOCALVAR ui5b heardCount;
LOCALVAR ui3p shown;
LOCALVAR ui5b lateX, lateY;

// ---- Disks ----

GLOBALOSGLUFUNC tMacErr vSonyTransfer(blnr IsWrite, ui3p Buffer, tDrive Drive_No, ui5r Sony_Start, ui5r Sony_Count, ui5r *Sony_ActCount)
{
	blnr fine = DiskMove(Drive_No, IsWrite, Buffer, Sony_Start, Sony_Count);
	if (nullpr != Sony_ActCount) *Sony_ActCount = fine ? Sony_Count : 0;
	return fine ? mnvm_noErr : mnvm_eofErr;
}
GLOBALOSGLUFUNC tMacErr vSonyGetSize(tDrive Drive_No, ui5r *Sony_Count) { *Sony_Count = DiskSize(Drive_No); return mnvm_noErr; }
GLOBALOSGLUFUNC tMacErr vSonyEject(tDrive Drive_No) { DiskEjectedNotify(Drive_No); DiskOut(Drive_No); return mnvm_noErr; }

int MacInsert(void)
{
	tDrive d;
	if (! FirstFreeDisk(&d)) return -1;
	DiskInsertNotify(d, falseblnr);
	return d;
}
int MacHas(int drive) { return vSonyIsInserted(drive); }

// ---- Sound ----

GLOBALOSGLUFUNC tpSoundSamp MySound_BeginWrite(ui4r n, ui4r *actL)
{
	if (heardCount + n > Sounds) heardCount = 0; // More than belongs to one turn never comes.
	*actL = n;
	return heard + heardCount;
}
GLOBALOSGLUPROC MySound_EndWrite(ui4r actL) { heardCount += actL; }
const uint8_t* MacSound(unsigned* count) { *count = heardCount; heardCount = 0; return heard; }

// ---- Time ----

GLOBALOSGLUPROC DoneWithDrawingForTick(void) { }
GLOBALOSGLUFUNC blnr ExtraTimeNotOver(void) { return trueblnr; } // It gets all the turns it should have, however long they take.
GLOBALOSGLUPROC WaitForNextTick(void) { }

// ---- Picture ----

void MacSize(unsigned* width, unsigned* height) { *width = vMacScreenWidth; *height = vMacScreenHeight; }

void MacPicture(uint32_t* to)
{
	// COMOSGLU.h keeps the picture as it was last sent.
	ui3p from = screencomparebuff;
	int i, b;
#if 0 != vMacScreenDepth
	if (UseColorMode)
	{
		uint32_t colours[CLUT_size];
		for (i = 0; i < CLUT_size; i++) colours[i] = (uint32_t)(CLUT_reds[i] >> 8) << 16 | (uint32_t)(CLUT_greens[i] >> 8) << 8 | CLUT_blues[i] >> 8;
		for (i = 0; i < vMacScreenNumPixels; i++) *to++ = colours[from[i]];
		return;
	}
#endif
	for (i = 0; i < vMacScreenMonoNumBytes; i++)
		for (b = 0x80; b != 0; b >>= 1) *to++ = from[i] & b ? 0 : 0xFFFFFF;
}

// ---- Keys and mouse ----

void MacKey(int key, int down) { Keyboard_UpdateKeyMap(key, down); }

void MacMouse(int x, int y, int down)
{
	// It takes what the mouse did one after the other, and only one press in several turns. Until then, how far it went is added up.
	lateX += x;
	lateY += y;
	if ((ui4r)(MyEvtQIn - MyEvtQOut) < MyEvtQSz / 2)
	{
		MyMousePositionSetDelta((ui4b)lateX, (ui4b)lateY);
		lateX = lateY = 0;
	}
	MyMouseButtonSet(down);
}

// ---- All of it ----

LOCALPROC Reserve(void)
{
	ReserveAllocOneBlock(&ROM, kROM_Size, 5, falseblnr);
	ReserveAllocOneBlock(&screencomparebuff, vMacScreenNumBytes, 5, trueblnr);
	EmulationReserveAlloc();
}

unsigned MacNeeds(void)
{
	ReserveAllocOffset = 0;
	ReserveAllocBigBlock = nullpr;
	Reserve();
	return (unsigned)ReserveAllocOffset;
}
unsigned MacRom(void) { return kROM_Size; }

extern int MacBegin(void);

int MacStart(void* memory, unsigned size, const void* rom, unsigned romSize, unsigned date)
{
	if (romSize != kROM_Size || size < MacNeeds()) return 0;
	ReserveAllocOffset = 0;
	ReserveAllocBigBlock = memory;
	Reserve();
	memcpy(ROM, rom, kROM_Size);
#if CurEmMd == kEmMd_II
	{
		/*
			The Mac II stops with an error of the system when a key with the
			clover leaf belongs to a menu that no other one shows, such as all
			of them in Marathon 2. Then there is only no title to light up, so
			it goes on instead.
		*/
		static const ui3b stop[] = { 0x30, 0x3C, 0xFF, 0x81, 0xA9, 0xC9 };
		if (0 == memcmp(ROM + 0x1176E, stop, sizeof(stop))) {
			ROM[0x1176E] = 0x4E; /* rts */
			ROM[0x1176F] = 0x75;
		}
	}
#endif
	CurMacDateInSeconds = date;
#if 0 != vMacScreenDepth
	ColorModeWorks = trueblnr; // It has to be there before the Mac is told which screens it has.
#endif
	InitKeyCodes();
	return MacBegin();
}

extern void MacRun(void);
void MacTick(unsigned date)
{
	CurMacDateInSeconds = date;
	++OnTrueTime;
	MacRun();
	if (MyEvtQNeedRecover)
	{
		MyEvtQNeedRecover = falseblnr;
		MyEvtQTryRecoverFromFull();
	}
}
void MacSpeed(int doublings) { SpeedValue = doublings; }
extern ui3p RAM;
uint8_t* MacMemory(void) { return RAM; }
unsigned MacMemorySize(void) { return kRAMa_Size + kRAMb_Size; }
void MacReset(void) { WantMacReset = trueblnr; }
int MacOff(void) { return ForceMacOff; }

