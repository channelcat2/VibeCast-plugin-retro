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
  # The console only looks at the lower bits of where sound lies and how much there is. Without that, some games reach for memory that isn't there.
  sed -i 's|dram\[ai->fifo\[0\].address/4\]|dram[(ai->fifo[0].address \& 0xfffff8)/4]|; s/ai->regs\[AI_LEN_REG\] & ~UINT32_C(7)/ai->regs[AI_LEN_REG] \& 0x3fff8/' mupen64plus-core/src/device/rcp/ai/ai_controller.c
  grep -c '0xfffff8\|0x3fff8' mupen64plus-core/src/device/rcp/ai/ai_controller.c | grep -qx 4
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
  git submodule update -q --init --recursive --depth 1
  cmake -S . -B out -G Ninja -DCMAKE_SYSTEM_NAME=Windows -DCMAKE_SYSTEM_PROCESSOR=x86_64 -DCMAKE_C_COMPILER=$cross-gcc -DCMAKE_CXX_COMPILER=$cross-g++ -DCMAKE_RC_COMPILER=$cross-windres \
    -DCMAKE_BUILD_TYPE=Release -DLIBRETRO=ON -DUSE_VULKAN=OFF -DCMAKE_SHARED_LINKER_FLAGS=-static
  ninja -C out
  cp out/flycast_libretro.dll .
  keep flycast_libretro.dll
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

for one in ${@:-bsnes mesen mgba blastem gearsystem mupen pcsx flycast mame}; do $one; done
