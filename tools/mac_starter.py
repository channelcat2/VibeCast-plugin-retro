"""Puts together the small program that opens a game on the Mac in place of its Finder, and writes core/mac/starter.h.

The Mac starts it as it would the Finder. It waits until the disk of the game is there, opens the game, and tells the emulator through
a sign in its own memory how far it is: 1 started, 2 the game is open, 3 the game was left, 4 all is
written down, 5 the game can't be opened. Before System 7 its memory goes to the game, so there it is said in ApplScratch as well. Everything here is our own work, for the 68000 and with the calls from Inside Macintosh.
"""
import os, struct

code, labels, holes = bytearray(), {}, []
def w(*words):
    for v in words: code.extend(struct.pack('>H', v & 0xFFFF))
def l(v): code.extend(struct.pack('>I', v & 0xFFFFFFFF))
def at(name): labels[name] = len(code)
def hole(name): holes.append((len(code), name)); w(0)
def bra(name): w(0x6000); hole(name)
def bne(name): w(0x6600); hole(name)
def beq(name): w(0x6700); hole(name)
def bcs(name): w(0x6500); hole(name)
def bsr(name): w(0x6100); hole(name)
def lea(reg, off): w(0x41EC | reg << 9, off)      # lea off(a4),aN
def pea(off): w(0x486C, off)                      # pea off(a4)
def trap(v): w(v)
def state(n): w(0x31FC, n, 0x0A7C, 0x397C, n, SIGN + 8)  # move.w #n,$A7C and SIGN+8(a4)

# Where things are, from a4 on.
PB, BUF, EV, PSN, INFO, LPB, CFG = 0, 128, 192, 208, 216, 276, 320
MARK, DEPTH, DATE, VOLUME, SPEC, LEN = CFG, CFG + 4, CFG + 6, CFG + 10, CFG + 38, CFG + 38 + 70 + 12
SIGN = CFG + 38 + 70

w(0, 1)                                           # The head of a segment: its first entry, and how many.
at('start')
w(0x49FA); hole('data')                           # lea data(pc),a4
w(0x0CB8); l(0x56424354); w(0x0A78)               # cmpi.l #'VBCT',$A78
bne('first')
w(0x0C78, 2, 0x0A7C)                              # cmpi.w #2,$A7C   Before System 7 it is started anew after the game.
beq('done')
at('first')
w(0x21FC); l(0x56424354); w(0x0A78)               # move.l #'VBCT',$A78
# The sign is only made here, so that the file it comes from, which may lie in memory too, isn't taken for it.
w(0x203C); l(~0x56624361); w(0x4680, 0x2940, SIGN, 0x2940, SIGN + 4)  # move.l #,d0, not.l d0, move.l d0,(a4) twice
state(1)
w(0x486D, 0xFFFC); trap(0xA86E)                   # InitGraf
trap(0xA8FE); trap(0xA912); trap(0xA850)          # InitFonts, InitWindows, InitCursor
w(0x3E3C, 1800)                                   # move.w #1800,d7
at('find')
w(0x2678, 0x030A)                                 # movea.l DrvQHdr+2,a3
at('drive')
w(0x200B); beq('mounted')                         # move.l a3,d0
bsr('clear')
w(0x316B, 6, 22); trap(0xA00F)                    # move.w 6(a3),22(a0), MountVol
w(0x2653); bra('drive')                           # movea.l (a3),a3
at('mounted')
w(0x7C01)                                         # moveq #1,d6
at('volume')
bsr('clear')
lea(1, BUF); w(0x2149, 18); w(0x3146, 28)         # move.l a1,18(a0), move.w d6,28(a0)
trap(0xA207); w(0x4A40); bne('nothere')           # PBHGetVInfo, tst.w d0
w(0x202C, DATE, 0xB0A8, 30); bne('next')          # move.l DATE(a4),d0, cmp.l 30(a0),d0
lea(1, VOLUME); lea(2, BUF)
w(0x7000, 0x1011)                                 # moveq #0,d0, move.b (a1),d0
at('letter')
w(0xB509); bne('next')                            # cmpm.b (a1)+,(a2)+
w(0x51C8); hole('letter')                         # dbra d0,letter
w(0x3968, 22, SPEC); bra('found')                 # move.w 22(a0),SPEC(a4)
at('next')
w(0x5246); bra('volume')                          # addq.w #1,d6
at('nothere')
bsr('wait')
w(0x5347); bne('find')                            # subq.w #1,d7
at('bad')
state(5)
at('stay')
bsr('wait'); bra('stay')

at('found')
w(0x0C78, 0x0700, 0x015A); bcs('old')             # cmpi.w #$700,SysVersion
w(0x302C, DEPTH); beq('launch')                   # move.w DEPTH(a4),d0
w(0x4267, 0x2F38, 0x08A4, 0x3F00, 0x3F3C, 1, 0x3F3C, 0, 0x303C, 0x0A13); trap(0xAAA2); w(0x301F)  # SetDepth of MainDevice
at('launch')
lea(0, LPB); lea(1, SPEC); w(0x2149, 16)
trap(0xA9F2); w(0x4A40); bne('bad')               # Launch
state(2)
at('running')
bsr('wait')
w(0x42AC, PSN, 0x42AC, PSN + 4, 0x7A00)           # clr.l twice, moveq #0,d5
at('process')
w(0x4267); pea(PSN); w(0x3F3C, 0x38); trap(0xA88F)  # GetNextProcess
w(0x301F); bne('counted')
w(0x4267); pea(PSN); pea(INFO); w(0x3F3C, 0x3A); trap(0xA88F)  # GetProcessInformation
w(0x301F); bne('process')
w(0x0CAC); l(0x464E4452); w(INFO + 16); beq('process')  # That is this one, which counts as the Finder.
w(0x082C, 2, INFO + 26); bne('process')           # btst: it only works in the background
w(0x5245); bra('process')
at('counted')
w(0x4A45); bne('running')

at('done')
w(0x49FA); hole('data')
state(3)
w(0x7C01)
at('flush')
bsr('clear'); w(0x3146, 28); trap(0xA207); w(0x4A40); bne('flushed')
w(0x4268, 28); trap(0xA013)                       # FlushVol
w(0x5246); bra('flush')
at('flushed')
state(4)
w(0x3F3C, 1); trap(0xA895)                        # Off
bra('stay')

at('old')                                         # One program at a time: there it takes the place of this one.
bsr('clear')
w(0x316C, SPEC, 22, 0x217C); l(0x4552494B); w(28, 0x216C, SPEC + 2, 48, 0x7001); trap(0xA260); w(0x4A40); bne('oldvol')  # OpenWD
at('oldvol')
trap(0xA015)                                      # SetVol
state(2)
lea(0, PB); lea(1, SPEC + 6); w(0x2089, 0x42A8, 4); trap(0xA9F2)
bra('bad')

at('clear')                                       # a0 = an empty parameter block
lea(0, PB); w(0x701F)
at('more')
w(0x4298, 0x51C8); hole('more')
lea(0, PB); w(0x4E75)

at('wait')
w(0x0C78, 0x0700, 0x015A); bcs('oldwait')
w(0x4267, 0x3F3C, 0xFFFF); pea(EV); w(0x4878, 6, 0x42A7); trap(0xA860); w(0x301F, 0x4E75)  # WaitNextEvent
at('oldwait')
trap(0xA9B4); w(0x4267, 0x3F3C, 0xFFFF); pea(EV); trap(0xA970); w(0x301F, 0x4E75)          # SystemTask, GetNextEvent

if len(code) % 4: w(0x4E71)
at('data')
for where, name in holes: struct.pack_into('>h', code, where, labels[name] - where)
data = bytearray(LEN)
struct.pack_into('>I', data, INFO, 60)
struct.pack_into('>IHHIHH', data, LPB, 0, 0, 0x4C43, 32, 0, 0x4C00)  # Goes on beside the game, which gets what memory there is.
data[MARK:MARK + 4] = b'VBCT'
whole = bytes(code + data)

jump = struct.pack('>IIII', 40, 0x400, 8, 32) + struct.pack('>HHHH', 0, 0x3F3C, 1, 0xA9F0)
size = struct.pack('>HII', 0x5880, 96 << 10, 64 << 10)
def fork(parts):
    body, refs = b'', []
    for kind, number, attrs, d in parts: refs.append((kind, number, attrs, len(body))); body += struct.pack('>I', len(d)) + d
    kinds = sorted({r[0] for r in refs})
    types, lists, place = struct.pack('>H', len(kinds) - 1), b'', 2 + 8 * len(kinds)
    for k in kinds:
        mine = [r for r in refs if r[0] == k]
        types += k + struct.pack('>HH', len(mine) - 1, place + len(lists))
        for _, number, attrs, off in mine: lists += struct.pack('>hHII', number, 0xFFFF, attrs << 24 | off, 0)
    m = bytes(24) + struct.pack('>HH', 28, 28 + len(types) + len(lists)) + types + lists
    head = struct.pack('>IIII', 256, 256 + len(body), len(body), len(m))
    return head + bytes(240) + body + m
all = fork([(b'CODE', 0, 0x20, jump), (b'CODE', 1, 0x14, whole), (b'SIZE', -1, 0x20, size)])
place = all.index(b'VBCT', all.index(bytes(code[-8:])))
here = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
with open(f'{here}/core/mac/starter.h', 'w', newline='\n') as f:
    f.write('// SPDX-License-Identifier: GPL-2.0-or-later\n// Made by tools/mac_starter.py, where it can be read: the program that opens a game in place of the Finder.\n#pragma once\n'
            f'constexpr unsigned Wishes = {place + 4}; // The colours, then when its disk was made and what it is called, then two bytes, the folder and the name of the game.\n'
            'static const uint8_t Starter[] =\n{\n' + '\n'.join('    ' + ' '.join(f'0x{b:02X},' for b in all[i:i + 24]) for i in range(0, len(all), 24)) + '\n};\n')
print(len(code), 'bytes of program,', len(all), 'in all, wishes at', place + 4)
