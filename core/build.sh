#!/bin/bash
# Builds the emulators from their sources, each at a fixed version.
# Runs on Linux, or in WSL, with git, make, cmake, ninja, nasm, gawk and the packages gcc-mingw-w64-x86-64-posix and g++-mingw-w64-x86-64-posix.
#
#   core/build.sh                 leaves all of them in core/
#   core/build.sh mesen mgba      only these
#
# CORES_WORK names a folder that keeps the sources for another time.
set -e
here=$(cd "$(dirname "$0")" && pwd)
work=${CORES_WORK:-$(mktemp -d)}
mkdir -p "$work/bin"
cross=x86_64-w64-mingw32
# The posix kind, under the plain names that the makefiles call.
for t in gcc g++; do ln -sf "$(command -v $cross-$t-posix)" "$work/bin/$cross-$t"; done
export PATH="$work/bin:$PATH"
tools="CC=$cross-gcc CXX=$cross-g++ AR=$cross-ar"
jobs=-j$(nproc)

# Into $work/<name>, clean, at this version.
get() {
  cd "$work"
  [ -d "$1" ] || git clone -q --filter=blob:none "$2" "$1"
  cd "$1"
  git cat-file -e "$3^{commit}" 2>/dev/null || git fetch -q origin "$3"
  git checkout -q -f "$3"
  git clean -q -fdx
}

# Everything of the compiler's own goes into the file, so that only libraries every Windows has are needed.
keep() {
  $cross-strip "$1"
  cp "$1" "$here/"
  echo "$(basename "$1"): $(stat -c %s "$1") bytes, needs $($cross-objdump -p "$1" | sed -n 's/.*DLL Name: //p' | tr '\n' ' ')"
}

bsnes() { # Super Nintendo. GPL 3 or later.
  get bsnes-libretro https://github.com/libretro/bsnes-libretro.git f9344df74b3a6de49996cd4841038443ef595502
  sed -i "s/ -Wl,-Bdynamic//" bsnes/target-libretro/GNUmakefile
  # The shadow stack of the processor made games with a Super FX need up to 70 ms for a picture, and the sound came in portions of 800.
  git apply "$here/patches/bsnes.patch"
  # No OpenMP: its waiting threads would keep the processor busy for nothing.
  make -C bsnes $jobs target=libretro binary=library platform=windows local=false openmp=false compiler=$cross-g++ flags.cpp="-x c++ -std=gnu++17"
  keep bsnes/out/bsnes_libretro.dll
}

mesen() { # Nintendo Entertainment System. GPL 3.
  get Mesen https://github.com/libretro/Mesen.git db07fcfce64cb09e95b4c61bff39d94c457eeddb
  sed -i "s/-static-libgcc -static-libstdc++/-static/; s/-std=c++11/-std=gnu++17/" Libretro/Makefile
  # On Windows, plain names of files only reach those in letters of the system's own language.
  python3 - << 'FILES'
path = 'Utilities/UTF8Util.h'
text = open(path).read()
for kind, way in (('ifstream', 'in'), ('ofstream', 'out')):
    text = text.replace(f'\tusing std::{kind};', f"""\tstruct {kind} : std::{kind} {{
\t\t{kind}() {{}}
\t\t{kind}(const std::string &name, std::ios::openmode mode = std::ios::{way}) : std::{kind}(utf8::decode(name).c_str(), mode) {{}}
\t}};""")
open(path, 'w').write(text)
FILES
  make -C Libretro $jobs platform=win $tools
  keep Libretro/mesen_libretro.dll
}

mgba() { # Game Boy, Game Boy Color and Game Boy Advance. MPL 2.
  get mgba https://github.com/libretro/mgba.git 0756cfb071bf1031b60777cfa02efa360a015c32
  # Games with an MBC2, such as Kirby's Pinball Land, read their save from where it no longer was, and crashed.
  git apply "$here/patches/mgba.patch"
  cmake -S . -B b -G Ninja -DCMAKE_SYSTEM_NAME=Windows -DCMAKE_SYSTEM_PROCESSOR=x86_64 -DCMAKE_C_COMPILER=$cross-gcc -DCMAKE_CXX_COMPILER=$cross-g++ -DCMAKE_RC_COMPILER=$cross-windres \
    -DCMAKE_BUILD_TYPE=Release -DBUILD_LIBRETRO=ON -DSKIP_LIBRARY=ON -DBUILD_QT=OFF -DBUILD_SDL=OFF -DUSE_ZLIB=OFF -DUSE_MINIZIP=OFF -DUSE_LIBZIP=OFF -DUSE_LZMA=OFF -DUSE_PNG=OFF -DCMAKE_SHARED_LINKER_FLAGS=-static
  ninja -C b
  keep b/mgba_libretro.dll
}

blastem() { # Genesis. GPL 3 or later.
  get blastem https://github.com/libretro/blastem.git b910633a2564a167939891c1c66b8b8de0c6f22f
  MSYSTEM=MINGW64 make -f Makefile.libretro $jobs CC=$cross-gcc AR=$cross-ar
  keep blastem_libretro.dll
}

gearsystem() { # Master System and Game Gear. GPL 3.
  get Gearsystem https://github.com/drhelius/Gearsystem.git 090621cce273b2b98cbfeca21e7c84e2cd849404
  sed -i "s/-static-libgcc -static-libstdc++/-static/" platforms/libretro/Makefile
  make -C platforms/libretro $jobs platform=win $tools
  keep platforms/libretro/gearsystem_libretro.dll
}

mupen() { # Nintendo 64. GPL 2 or later in every file, and one file under GPL 3, so GPL 3.
  get mupen64plus-libretro-nx https://github.com/libretro/mupen64plus-libretro-nx.git 8623e490a8773fcb6c10f424cebbdb0ac44e88ea
  sed -i "s/-static-libgcc -static-libstdc++/-static/" Makefile
  python3 - "$here/bridge.c" << 'BRIDGE'
import re, sys
path = 'libretro/libretro.c'
text = open(path).read()
text = text.replace('co_switch(game_thread)', 'enter_game()')
text = text.replace('retro_environment_t environ_cb = NULL;', 'retro_environment_t environ_cb = NULL;\nstatic void enter_game(void);', 1)
for name, kind in (('video_cb', 'video'), ('audio_batch_cb', 'audio'), ('poll_cb', 'poll'), ('input_cb', 'input')):
    text, n = re.subn(r'\{ ' + name + r' = cb; \}', '{ real_' + kind + ' = cb; ' + name + ' = bridge_' + kind + '; }', text)
    assert n == 1, name
text, n = re.subn(r'\n    environ_cb = cb;', '\n    real_environ = cb;\n    environ_cb = bridge_environ;', text)
assert n == 1
at = text.index('\nvoid retro_set_video_refresh')
text = text[:at] + '\n#include "bridge.c"' + text[at:]
open(path, 'w').write(text)
open('libretro/bridge.c', 'w').write(open(sys.argv[1]).read().replace('\r', ''))
BRIDGE
  sed -i 's/exit(1);/game_gave_up();/; 1i __attribute__((noreturn)) void game_gave_up(void);' mupen64plus-core/src/device/r4300/new_dynarec/new_dynarec.c
  sed -i 's/exit(1);/game_gave_up();/' mupen64plus-core/src/device/r4300/new_dynarec/x64/assem_x64.c
  # Code that GoldenEye 007 runs straight from its cartridge does not lie in the memory of the console, so there is no page of it to watch. Without this the
  # emulator wrote to an address that depended on where Windows had put both, and the game mostly ended at once.
  python3 - << 'CARTRIDGE'
path = 'mupen64plus-core/src/device/r4300/new_dynarec/new_dynarec.c'
text = open(path).read()
for old, new in (('      g_dev.r4300.cached_interp.invalid_code[j]=0;\n      g_dev.r4300.new_dynarec_hot_state.memory_map[j]|=WRITE_PROTECT;\n',
                  '      if((u_int)j>=0x80000&&(u_int)j<0x80800) {\n        g_dev.r4300.cached_interp.invalid_code[j]=0;\n        g_dev.r4300.new_dynarec_hot_state.memory_map[j]|=WRITE_PROTECT;\n      }\n'),
                 ('              inv|=g_dev.r4300.cached_interp.invalid_code[j];\n', '              if(j>=0x80000&&j<0x80800) inv|=g_dev.r4300.cached_interp.invalid_code[j];\n')):
    assert text.count(old) == 1, old
    text = text.replace(old, new)
open(path, 'w').write(text)
CARTRIDGE
  # The console only looks at the lower bits of where sound lies and how much there is. Without that, some games reach for memory that isn't there.
  sed -i 's|dram\[ai->fifo\[0\].address/4\]|dram[(ai->fifo[0].address \& 0xfffff8)/4]|; s/ai->regs\[AI_LEN_REG\] & ~UINT32_C(7)/ai->regs[AI_LEN_REG] \& 0x3fff8/' mupen64plus-core/src/device/rcp/ai/ai_controller.c
  grep -c '0xfffff8\|0x3fff8' mupen64plus-core/src/device/rcp/ai/ai_controller.c | grep -qx 4
  # The shaders of a game are only kept when the program behind the pictures is closed, which here never happened, so each run made them all again
  # while it was played. Now they are kept when the game ends, in the folder that the plugin names. No text over the picture meanwhile.
  python3 - << 'SHADERS'
def change(path, *pairs):
    text = open(path).read()
    for old, new in pairs:
        assert text.count(old) == 1, (path, old, text.count(old))
        text = text.replace(old, new)
    open(path, 'w').write(text)
change('GLideN64/src/Combiner.h', ('\tvoid destroy();', '\tvoid destroy();\n\tvoid keep() const { if (!m_combiners.empty()) _saveShadersStorage(); }'))
change('GLideN64/src/CommonPluginAPI.cpp', ('EXPORT void CALL gln64DestroyGfxContext(void)', 'EXPORT void CALL gln64KeepShaders(void) { CombinerInfo::get().keep(); }\n\nEXPORT void CALL gln64DestroyGfxContext(void)'),
    ('#include "PluginAPI.h"', '#include "PluginAPI.h"\n#include "Combiner.h"'))
change('GLideN64/src/DisplayLoadProgress.cpp', ('\tva_list args;', '\treturn;\n\tva_list args;'))
change('libretro/libretro.c', ('static void context_destroy(void)\n{\n    if(current_rdp_type == RDP_PLUGIN_GLIDEN64)\n    {', 'extern void gln64KeepShaders(void);\nstatic void context_destroy(void)\n{\n    if(current_rdp_type == RDP_PLUGIN_GLIDEN64)\n    {\n       if (emu_initialized) gln64KeepShaders();'))
change('custom/GLideN64/mupenplus/CommonAPIImpl_mupenplus.cpp', ('void PluginAPI::GetUserCachePath(wchar_t * _strPath)\n{', """void PluginAPI::GetUserCachePath(wchar_t * _strPath)
{
	retro_variable named = { "vibecast_shaders", nullptr };
	if (environ_cb(RETRO_ENVIRONMENT_GET_VARIABLE, &named) && named.value && *named.value) {
		_getWSPath((std::string(named.value) + "/").c_str(), _strPath);
		return;
	}"""))
SHADERS
  # Drawing takes no time here, so some games come to more pictures than the console ever drew, some of which stay twice as long as others, which looks
  # choppy. For those the plugin says for how many pictures of the television each of theirs stays at least: drawing then takes as long as that needs.
  # When the last one came is kept in a register that no game uses, because that is part of a saved moment.
  python3 - << 'EVEN'
def change(path, *pairs):
    text = open(path).read()
    for old, new in pairs:
        assert text.count(old) == 1, (path, old, text.count(old))
        text = text.replace(old, new)
    open(path, 'w').write(text)
change('mupen64plus-core/src/device/rcp/rsp/rsp_core.c',
    ('void do_SP_Task(struct rsp_core* sp)', """int even_pictures = 1;

/* until a picture may be ready, so that the last one stays for long enough */
static uint32_t drawing_takes(struct rsp_core* sp)
{
    uint32_t *last = &sp->dp->dps_regs[DPS_BUFTEST_DATA_REG];
    const uint32_t* next = get_event(&sp->mi->r4300->cp0.q, VI_INT);
    uint32_t now = r4300_cp0_regs(&sp->mi->r4300->cp0)[CP0_COUNT_REG], one = g_dev.vi.delay;
    if (even_pictures > 1 && next && one) {
        /* right after the television began with the picture that is so much later than the last one */
        int32_t left = (int32_t)(*last + one * even_pictures + one / 16 - now);
        if (left > 4000 && (uint32_t)left <= one * even_pictures + one / 16) {
            *last += one * even_pictures;
            return left;
        }
        *last = *next - one;
    }
    return 4000;
}

void do_SP_Task(struct rsp_core* sp)"""),
    ('DP_INT, 4000);', 'DP_INT, drawing_takes(sp));'))
change('libretro/libretro.c', ('static void update_variables(bool startup)\n{', """extern int even_pictures;
static void update_variables(bool startup)
{
    struct retro_variable even = { "vibecast_even", NULL };
    even_pictures = environ_cb(RETRO_ENVIRONMENT_GET_VARIABLE, &even) && even.value ? atoi(even.value) : 1;"""))
EVEN
  # The BattleTanx games ask how long the console has been on, and below half a second they set a timer before there is a list for it, and stop for good. Half a
  # second had always passed on the console. Here the start of a cartridge takes less, so the clock begins later for the games that the plugin names.
  python3 - << 'CLOCK'
def change(path, *pairs):
    text = open(path).read()
    for old, new in pairs:
        assert text.count(old) == 1, (path, old, text.count(old))
        text = text.replace(old, new)
    open(path, 'w').write(text)
change('mupen64plus-core/src/device/r4300/interrupt.c', ('void translate_event_queue(struct cp0* cp0, unsigned int base)\n{', """uint32_t count_at_start = 0;

void translate_event_queue(struct cp0* cp0, unsigned int base)
{
    /* the start of the cartridge sets the clock to 0, once */
    if (base == 0) {
        base = count_at_start;
        count_at_start = 0;
    }
"""))
change('libretro/libretro.c', ('extern int even_pictures;\nstatic void update_variables(bool startup)\n{', """extern int even_pictures;
extern uint32_t count_at_start;
static void update_variables(bool startup)
{
    /* in ms, of which the clock counts 46875 each */
    struct retro_variable on = { "vibecast_on", NULL };
    if (startup) count_at_start = environ_cb(RETRO_ENVIRONMENT_GET_VARIABLE, &on) && on.value ? (uint32_t)atoi(on.value) * 46875 : 0;"""))
CLOCK
  # Gauntlet Legends hands over lists of drawing that aren't complete yet, and the chip waits for the rest. When the game wants sound mixed meanwhile, it
  # asks for a pause. Without an answer the sound had to wait for the whole picture, came too late and out of order, and crackled.
  python3 - << 'PAUSE'
path = 'mupen64plus-core/src/device/rcp/rsp/rsp_core.c'
text = open(path).read()
old = """    if ((sp->regs[SP_STATUS_REG] & (SP_STATUS_HALT | SP_STATUS_BROKE)) == 0)
    {"""
assert text.count(old) == 1
open(path, 'w').write(text.replace(old, """    if ((sp->regs[SP_STATUS_REG] & (SP_STATUS_HALT | SP_STATUS_BROKE)) == 0 && sp->mem[0xfc0/4] == 1 && (sp->regs[SP_STATUS_REG] & SP_STATUS_YIELD))
    {
        /* it stops here, and goes on where it was when the game starts it again */
        sp->regs[SP_STATUS_REG] |= SP_STATUS_YIELDED;
        sp->mi->regs[MI_INTR_REG] |= MI_INTR_SP;
    }
    else if ((sp->regs[SP_STATUS_REG] & (SP_STATUS_HALT | SP_STATUS_BROKE)) == 0)
    {"""))
PAUSE
  # At each interrupt the made code throws away an address to return to. Processors with a shadow stack keep a second list of those, where it stayed. After a
  # million of them the game ended: Gauntlet Legends within a minute, others after half an hour or more. So it goes from there as well.
  python3 - << 'SHADOW'
path = 'mupen64plus-core/src/device/r4300/new_dynarec/x64/linkage_x64.asm'
text = open(path).read()
forget = """    db      0f3h, 48h, 0fh, 1eh, 0c8h   ;rdsspq rax
    test    rax,    rax
    je      %s
    mov     eax,    1
    db      0f3h, 48h, 0fh, 0aeh, 0e8h  ;incsspq rax
%s:
"""
for old, name in (('_D1:\n    mov     ARG1_REG,    eax\n', '_S1'), ('_E1:\n    add     rsp,    -8\n', '_S2'), ('_E2:\n    add     rsp,    8    ;pop return address\n', '_S3')):
    assert text.count(old) == 1, old
    text = text.replace(old, old + '    xor     eax,    eax\n' + forget % (name, name))
open(path, 'w').write(text)
SHADOW
  # Pokemon Snap judges a photo by drawing it again, 64 by 48 pixels large and twice, each time with a depth buffer of its own for every Pokemon, and counting in
  # those where a Pokemon is seen. No picture had a Pokemon in it here, so none could be shown to Professor Oak: with copyAuxToRDRAM the colours were written
  # over the depths, which only comes out right with a slower processor mode, and without it every other drawing took the depth buffer to be as wide as the
  # screen. The console always takes the width of the picture. It also counts pixels that a Pokemon only touches, so the sizes would be too small without that.
  python3 - << 'SNAP'
def change(path, *pairs):
    text = open(path).read()
    for old, new in pairs:
        assert text.count(old) == 1, (path, old, text.count(old))
        text = text.replace(old, new)
    open(path, 'w').write(text)
change('custom/GLideN64/GLideN64.custom.ini.h', ('"generalEmulation\\\\rdramImageDitheringMode=1\\n"\n"frameBufferEmulation\\\\copyAuxToRDRAM=1\\n"\n"frameBufferEmulation\\\\copyToRDRAM=1\\n"\n"frameBufferEmulation\\\\fbInfoDisabled=0\\n"',
    '"generalEmulation\\\\rdramImageDitheringMode=1\\n"\n"frameBufferEmulation\\\\copyToRDRAM=1\\n"\n"frameBufferEmulation\\\\fbInfoDisabled=0\\n"'))
change('GLideN64/src/DepthBufferRender/DepthBufferRender.cpp', ('#include "DepthBufferRender.h"', '#include "DepthBufferRender.h"\n#include "Config.h"'),
    ('void Rasterize(vertexi * vtx, int vertices, int dzdx)\n{', """/* every pixel of which one of the 8 points is inside that the console looks at, in a depth buffer as wide as the picture */
static void RasterizeTouched(const vertexi * vtx, int vertices)
{
	double x[16], y[16], z[16];
	if (vertices < 3 || vertices > 16)
		return;
	for (int n = 0; n < vertices; ++n) {
		x[n] = vtx[n].x / 65536.0;
		y[n] = vtx[n].y / 65536.0;
		z[n] = vtx[n].z;
	}
	/* how the depth goes on, from the largest triangle in it */
	double area = 0.0, best = 0.0, zx = 0.0, zy = 0.0;
	for (int n = 1; n + 1 < vertices; ++n) {
		const double ax = x[n] - x[0], ay = y[n] - y[0], bx = x[n + 1] - x[0], by = y[n + 1] - y[0], twice = ax * by - bx * ay;
		area += twice;
		if (std::abs(twice) > std::abs(best)) {
			best = twice;
			zx = ((z[n] - z[0]) * by - (z[n + 1] - z[0]) * ay) / twice;
			zy = ((z[n + 1] - z[0]) * ax - (z[n] - z[0]) * bx) / twice;
		}
	}
	if (best == 0.0)
		return;
	const double turn = area < 0.0 ? -1.0 : 1.0;
	const double zMin = std::max(0.0, *std::min_element(z, z + vertices)), zMax = std::max(zMin, *std::max_element(z, z + vertices));
	const int width = static_cast<int>(gDP.colorImage.width);
	const int x0 = static_cast<int>(std::max(std::floor(*std::min_element(x, x + vertices)), static_cast<double>(gDP.scissor.ulx)));
	const int y0 = static_cast<int>(std::max(std::floor(*std::min_element(y, y + vertices)), static_cast<double>(gDP.scissor.uly)));
	const int x1 = static_cast<int>(std::min(std::ceil(*std::max_element(x, x + vertices)), std::min(static_cast<double>(gDP.scissor.lrx), static_cast<double>(width))));
	const int y1 = static_cast<int>(std::min(std::ceil(*std::max_element(y, y + vertices)), static_cast<double>(gDP.scissor.lry)));
	const u16 * const zLUT = depthBufferList().getZLUT();
	for (int py = y0; py < y1; ++py) {
		for (int px = x0; px < x1; ++px) {
			bool touched = false;
			for (int s = 0; s < 8 && !touched; ++s) {
				const double sy = py + (s >> 1) * 0.25, sx = px + (s & 1) * 0.5 + (s >> 1 & 1) * 0.25;
				touched = true;
				for (int n = 0; n < vertices && touched; ++n) {
					const int m = n + 1 == vertices ? 0 : n + 1;
					touched = ((x[m] - x[n]) * (sy - y[n]) - (y[m] - y[n]) * (sx - x[n])) * turn >= 0.0;
				}
			}
			if (!touched)
				continue;
			const double depth = std::min(std::max(z[0] + zx * (px - x[0]) + zy * (py - y[0]), zMin), zMax);
			const u32 at = gDP.depthImageAddress + ((static_cast<u32>(px + py * width) ^ 1) << 1);
			if (at + 1 > RDRAMSize)
				return;
			const u16 encodedZ = zLUT[std::min(static_cast<int>(depth / 8192.0), 0x3FFFF)];
			u16 & there = *reinterpret_cast<u16*>(RDRAM + at);
			if (encodedZ < there)
				there = encodedZ;
		}
	}
}

void Rasterize(vertexi * vtx, int vertices, int dzdx)
{
	if ((config.generalEmulation.hacks & hack_Snap) != 0 && gDP.colorImage.width == 64) {
		RasterizeTouched(vtx, vertices);
		return;
	}
"""), ('#include <algorithm>', '#include <algorithm>\n#include <cmath>'))
SNAP
  # GLideN64 draws. Angrylion says nothing about its licence, and paraLLEl needs Vulkan from whoever shows the picture.
  MSYSTEM=MINGW64 make $jobs platform=win $tools CC_AS=$cross-gcc STRINGS=$cross-strings HAVE_THR_AL=0 HAVE_PARALLEL_RDP=0 HAVE_PARALLEL_RSP=0 LLE=0
  keep mupen64plus_next_libretro.dll
}

pcsx() { # PlayStation. GPL 2 or later.
  get pcsx_rearmed https://github.com/libretro/pcsx_rearmed.git e18c57469424764a191275868fa292da5899cb42
  git submodule update -q --init
  sed -i "s/-static-libgcc -static-libstdc++/-static/" Makefile.libretro
  make -f Makefile.libretro $jobs platform=win $tools
  keep pcsx_rearmed_libretro.dll
}

flycast() { # Dreamcast. GPL 2 or later.
  get flycast https://github.com/flyinghead/flycast.git 5aa091fde632fb332c8d8c34e280d62dc951954c
  # Each run is one refresh of the console, also while a game draws less often. Otherwise it would run too fast then.
  git apply "$here/patches/flycast.patch"
  git submodule update -q --init --recursive --depth 1
  cmake -S . -B out -G Ninja -DCMAKE_SYSTEM_NAME=Windows -DCMAKE_SYSTEM_PROCESSOR=x86_64 -DCMAKE_C_COMPILER=$cross-gcc -DCMAKE_CXX_COMPILER=$cross-g++ -DCMAKE_RC_COMPILER=$cross-windres \
    -DCMAKE_BUILD_TYPE=Release -DLIBRETRO=ON -DUSE_VULKAN=OFF -DCMAKE_SHARED_LINKER_FLAGS=-static
  ninja -C out
  cp out/flycast_libretro.dll .
  keep flycast_libretro.dll
}

scummvm() { # Myst. GPL 3 or later.
  get scummvm https://github.com/scummvm/scummvm.git 7d2709da5136866589f7602f5f5a7b17de03420e
  # Places to go on at, buttons for a page and the map, a clock that stands still with the game, any letters in the names of folders, and no list of games.
  git apply "$here/patches/scummvm.patch"
  cd backends/platform/libretro
  printf 'mohawk\nmyst\nmystme\n' > lite_engines.list
  make $jobs platform=win BUILD_64BIT=1 LITE=1 USE_LIBCO=0 HAVE_OPENGL=0 USE_IMGUI=0 USE_MT32EMU=0 USE_FLUIDSYNTH=0 $tools AR="$cross-ar cru" LD=$cross-g++ RANLIB=$cross-ranlib
  keep scummvm_libretro.dll
}

mame() { # Arcade. GPL 2 or later. Takes an hour or two, a compiler of version 13 or newer, and the headers of SDL 2 for mingw.
  get mame https://github.com/libretro/mame.git cc989eb6a2682f4f49ed968cfe24176714c933bf
  # The buttons for a coin and to start, held together, would end the game or open a menu of the emulator.
  git apply "$here/patches/mame.patch"
  # Only the machines in the list, or it would be three times as large.
  MINGW64=/usr make $jobs REGENIE=1 VERBOSE=0 NOWERROR=1 OSD=retro CONFIG=libretro NO_USE_MIDI=1 NO_USE_PORTAUDIO=1 TARGETOS=windows CROSS_BUILD=1 PTR64=1 OVERRIDE_CC=$cross-gcc OVERRIDE_CXX=$cross-g++ \
    OVERRIDE_AR=$cross-ar AR=$cross-ar WINDRES=$cross-windres SUBTARGET=vibecast SOURCES=$(paste -sd, "$here/arcade.txt")
  mv vibecast_libretro.dll mame_libretro.dll
  keep mame_libretro.dll
  # Larger than a file may be on GitHub.
  (cd "$here" && rm -f mame_libretro.zip && zip -9 -q mame_libretro.zip mame_libretro.dll && rm mame_libretro.dll)
}

for one in ${@:-bsnes mesen mgba blastem gearsystem mupen pcsx flycast scummvm mame}; do $one; done
