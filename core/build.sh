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
  # The ground of Super Mario 64 is made of pieces that don't quite meet, and the sky showed in thin and dotted lines between them. The console hides such
  # gaps, since it draws each pixel that a triangle only touches. See closeSeams below.
  python3 - << 'SEAMS'
def change(path, *pairs):
    text = open(path).read()
    for old, new in pairs:
        assert text.count(old) == 1, (path, old, text.count(old))
        text = text.replace(old, new)
    open(path, 'w').write(text)
change('GLideN64/src/SoftwareRender.cpp', ('f32 renderAndDrawTriangles(const SPVertex *_pVertices,', """/* 1: the hairline gaps between pieces of a scene are closed */
extern "C" { int close_seams = 0; }

/* The edges of solid surfaces in this picture that no other triangle shares, in pixels of the console. */
struct OpenEdge
{
	f32 x, y, dx, dy, length; /* where it begins, and its direction */
	f32 ox, oy; /* away from the surface */
	f32 w0, w1;
	u64 key;
	u32 seen;
};

class OpenEdges
{
public:
	void begin()
	{
		if (m_list == dwnd().getBuffersSwapCount() && m_image == gDP.colorImage.address)
			return;
		m_list = dwnd().getBuffersSwapCount();
		m_image = gDP.colorImage.address;
		m_edges.clear();
		m_entries.clear();
		std::fill(std::begin(m_first), std::end(m_first), -1);
	}

	/* each edge that lies along this one */
	template <typename F> void near(const OpenEdge & _edge, F _found)
	{
		++m_look;
		cells(_edge, 1.5f, [&](u32 cell) {
			for (s32 at = m_first[cell]; at >= 0; at = m_entries[at].next) {
				OpenEdge & other = m_edges[m_entries[at].edge];
				if (other.seen == m_look)
					continue;
				other.seen = m_look;
				_found(other);
			}
		});
	}

	void add(const OpenEdge & _edge)
	{
		if (m_edges.size() >= 20000)
			return;
		const u32 number = static_cast<u32>(m_edges.size());
		m_edges.push_back(_edge);
		m_edges.back().seen = 0;
		cells(_edge, 0.0f, [&](u32 cell) {
			m_entries.push_back({ number, m_first[cell] });
			m_first[cell] = static_cast<s32>(m_entries.size()) - 1;
		});
	}

private:
	static const s32 Wide = 80, High = 60;
	static constexpr f32 Size = 8.0f;
	struct Entry { u32 edge; s32 next; };

	/* the squares that an edge goes through */
	template <typename F> static void cells(const OpenEdge & _edge, f32 _margin, F _each)
	{
		const f32 x0 = _edge.x, y0 = _edge.y, x1 = x0 + _edge.dx * _edge.length, y1 = y0 + _edge.dy * _edge.length;
		const f32 top = std::min(y0, y1) - _margin, bottom = std::max(y0, y1) + _margin;
		const s32 from = static_cast<s32>(std::max(std::floor((top) / Size), 0.0f)), to = static_cast<s32>(std::min(std::floor(bottom / Size), High - 1.0f));
		for (s32 row = from; row <= to; ++row) {
			f32 left = std::min(x0, x1), right = std::max(x0, x1);
			if (std::abs(_edge.dy) > 1e-3f) {
				/* the part of it in this row */
				const f32 a = x0 + (row * Size - _margin - y0) / _edge.dy * _edge.dx, b = x0 + ((row + 1) * Size + _margin - y0) / _edge.dy * _edge.dx;
				left = std::max(left, std::min(a, b));
				right = std::min(right, std::max(a, b));
			}
			const s32 begin = static_cast<s32>(std::max(std::floor((left - _margin) / Size), 0.0f)), end = static_cast<s32>(std::min(std::floor((right + _margin) / Size), Wide - 1.0f));
			for (s32 column = begin; column <= end; ++column)
				_each(static_cast<u32>(row * Wide + column));
		}
	}

	std::vector<OpenEdge> m_edges;
	std::vector<Entry> m_entries;
	s32 m_first[Wide * High];
	u32 m_look = 0, m_list = ~0u, m_image = ~0u;
};

/* The console draws every pixel that a triangle touches, which hides gaps of less than a pixel between the pieces of a scene. Here only those are drawn
   whose middle lies inside, and there are many more of them, so what is behind shone through as thin or dotted lines. Where an edge has another one beside it
   that belongs to a surface on its other side, the surface goes on to there, just behind both, so nothing else in the picture changes. */
static void closeSeams(std::vector<SPVertex> & _vertices)
{
	const auto & mode = gDP.otherMode;
	if (close_seams == 0 || (gSP.geometryMode & G_ZBUFFER) == 0 || mode.cycleType > G_CYC_2CYCLE || mode.depthCompare == 0 || mode.depthUpdate == 0 ||
		mode.depthSource != G_ZS_PIXEL || mode.depthMode > ZMODE_INTER || mode.AAEnable == 0 || mode.forceBlender != 0 || mode.cvgXAlpha != 0 || mode.alphaCompare != 0)
		return;
	/* these small pictures of Pokemon Snap are counted, not shown */
	if ((config.generalEmulation.hacks & hack_Snap) != 0 && gDP.colorImage.width == 64)
		return;
	const f32 wide = gSP.viewport.vscale[0], high = gSP.viewport.vscale[1] * (GBI.isNegativeY() ? -1.0f : 1.0f);
	if (std::abs(wide) < 1.0f || std::abs(high) < 1.0f)
		return;

	static OpenEdges open;
	open.begin();

	/* most edges are shared by two triangles */
	const size_t count = _vertices.size();
	static std::vector<u64> corners, edges, sorted;
	corners.resize(count);
	for (size_t i = 0; i < count; ++i) {
		u32 at[3];
		memcpy(at, &_vertices[i].x, 8);
		memcpy(at + 2, &_vertices[i].w, 4);
		u64 sum = 0;
		for (u32 part : at) {
			sum = (sum ^ part) * 0x9E3779B97F4A7C15ull;
			sum ^= sum >> 29;
		}
		corners[i] = sum;
	}
	edges.clear();
	for (size_t i = 0; i < count; i += 3)
		for (size_t k = 0; k < 3; ++k)
			edges.push_back(corners[i + k] + corners[i + (k + 1) % 3]);
	sorted = edges;
	std::sort(sorted.begin(), sorted.end());

	for (size_t i = 0; i < count; i += 3) {
		const SPVertex tri[3] = { _vertices[i], _vertices[i + 1], _vertices[i + 2] };
		if (((tri[0].modify | tri[1].modify | tri[2].modify) & (MODIFY_XY | MODIFY_Z)) != 0 || tri[0].w <= 0.0f || tri[1].w <= 0.0f || tri[2].w <= 0.0f)
			continue;
		f32 x[3], y[3], z[3];
		for (u32 k = 0; k < 3; ++k) {
			x[k] = gSP.viewport.vtrans[0] + tri[k].x / tri[k].w * wide;
			y[k] = gSP.viewport.vtrans[1] + tri[k].y / tri[k].w * high;
			z[k] = tri[k].z / tri[k].w;
		}
		const f32 ax = x[1] - x[0], ay = y[1] - y[0], bx = x[2] - x[0], by = y[2] - y[0], twice = ax * by - bx * ay;
		if (!(std::abs(twice) > 1e-3f))
			continue;
		const f32 zx = ((z[1] - z[0]) * by - (z[2] - z[0]) * ay) / twice, zy = ((z[2] - z[0]) * ax - (z[1] - z[0]) * bx) / twice;
		for (u32 k = 0; k < 3; ++k) {
			const u64 key = edges[i + k];
			const auto same = std::equal_range(sorted.begin(), sorted.end(), key);
			if (same.second - same.first > 1)
				continue;
			const u32 n = (k + 1) % 3;
			OpenEdge edge;
			edge.x = x[k];
			edge.y = y[k];
			edge.dx = x[n] - x[k];
			edge.dy = y[n] - y[k];
			edge.length = std::sqrt(edge.dx * edge.dx + edge.dy * edge.dy);
			if (!(edge.length > 0.05f))
				continue;
			edge.dx /= edge.length;
			edge.dy /= edge.length;
			/* away from the third corner */
			edge.ox = twice > 0.0f ? edge.dy : -edge.dy;
			edge.oy = twice > 0.0f ? -edge.dx : edge.dx;
			edge.w0 = tri[k].w;
			edge.w1 = tri[n].w;
			edge.key = key;

			auto depth = [](const OpenEdge & e, f32 along) {
				const f32 part = std::min(std::max(along / e.length, 0.0f), 1.0f);
				return 1.0f / ((1.0f - part) / e.w0 + part / e.w1);
			};
			/* the surface at this part of the edge, that far outside of it. It lies a hundredth of the way further back, so that whatever is in the gap stays. */
			auto corner = [&](f32 along, f32 out) {
				const f32 part = along / edge.length, u = part * edge.w0 / (edge.w1 + part * (edge.w0 - edge.w1));
				const SPVertex & p = tri[k], & q = tri[n];
				SPVertex to = p;
				auto between = [u](f32 one, f32 two) { return one + (two - one) * u; };
				to.x = between(p.x, q.x); to.y = between(p.y, q.y); to.z = between(p.z, q.z); to.w = between(p.w, q.w);
				to.r = between(p.r, q.r); to.g = between(p.g, q.g); to.b = between(p.b, q.b); to.a = between(p.a, q.a);
				to.s = between(p.s, q.s); to.t = between(p.t, q.t);
				const f32 mx = edge.ox * out, my = edge.oy * out, further = to.z + std::max(zx * mx + zy * my, 0.0f) * to.w + std::max((to.w - to.z) * 0.01f, to.w * 1e-5f);
				to.x += mx / wide * to.w;
				to.y += my / high * to.w;
				to.z = to.z <= to.w ? std::min(further, to.w) : further;
				return to;
			};

			open.near(edge, [&](const OpenEdge & other) {
				/* the same corners leave no gap, and it has to be a surface on the other side */
				if (other.key == edge.key || other.ox * edge.ox + other.oy * edge.oy > -0.97f)
					return;
				const f32 rx = other.x - edge.x, ry = other.y - edge.y;
				const f32 t0 = rx * edge.dx + ry * edge.dy, d0 = rx * edge.ox + ry * edge.oy;
				const f32 ends = other.dx * edge.dx + other.dy * edge.dy, leans = other.dx * edge.ox + other.dy * edge.oy;
				const f32 t1 = t0 + ends * other.length;
				const f32 from = std::max(std::min(t0, t1), 0.0f), to = std::min(std::max(t0, t1), edge.length);
				if (to - from < 0.02f)
					return;
				/* how wide the gap is at both ends */
				const f32 g0 = d0 + (from - t0) / ends * leans, g1 = d0 + (to - t0) / ends * leans;
				if (std::max(g0, g1) > 1.0f || std::min(g0, g1) < -0.5f)
					return;
				for (f32 at : { from, to }) {
					const f32 here = depth(edge, at), there = depth(other, (at - t0) / ends);
					if (std::abs(here - there) > 0.015f * std::max(here, there))
						return;
				}
				const f32 begin = std::max(from - 0.1f, 0.0f), end = std::min(to + 0.1f, edge.length);
				const SPVertex a = corner(begin, 0.0f), b = corner(end, 0.0f), c = corner(begin, std::max(g0, 0.0f) + 0.05f), d = corner(end, std::max(g1, 0.0f) + 0.05f);
				/* the same way round as the triangle */
				for (const SPVertex & v : { b, a, c, b, c, d })
					_vertices.push_back(v);
			});
			open.add(edge);
		}
	}
}

f32 renderAndDrawTriangles(const SPVertex *_pVertices,"""),
  ('\tif (!vResult.empty()) {\n', '\tif (!vResult.empty()) {\n\t\tcloseSeams(vResult);\n'),
  ('#include <vector>', '#include <vector>\n#include <cmath>\n#include <cstring>\n#include "DisplayWindow.h"'))
change('libretro/libretro.c', ('extern int even_pictures;\nextern uint32_t count_at_start;\nstatic void update_variables(bool startup)\n{', """extern int even_pictures;
extern uint32_t count_at_start;
extern int close_seams;
static void update_variables(bool startup)
{
    struct retro_variable seams = { "vibecast_seams", NULL };
    close_seams = environ_cb(RETRO_ENVIRONMENT_GET_VARIABLE, &seams) && seams.value ? atoi(seams.value) : 0;"""))
SEAMS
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
