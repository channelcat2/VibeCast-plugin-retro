#!/bin/bash
# Builds the emulator core bsnes_libretro.dll from the source of libretro's bsnes, at a fixed version.
# Runs on Linux, or in WSL, with the packages g++-mingw-w64-x86-64-posix and make, and git.
#
#   core/build.sh            leaves core/bsnes_libretro.dll
#
# A checkout that is already there can be given as BSNES_SOURCE.
set -e
commit=f9344df74b3a6de49996cd4841038443ef595502
here=$(cd "$(dirname "$0")" && pwd)
work=${BSNES_WORK:-$(mktemp -d)}
mkdir -p "$work"
cd "$work"
if [ -n "$BSNES_SOURCE" ]; then git clone -q "$BSNES_SOURCE" bsnes-libretro
else git clone -q --filter=blob:none https://github.com/libretro/bsnes-libretro.git; fi
cd bsnes-libretro
git checkout -q $commit
sed -i "s/ -Wl,-Bdynamic//" bsnes/target-libretro/GNUmakefile
# Everything of the compiler's own goes into the file. No OpenMP: its waiting threads would keep the processor busy for nothing.
make -C bsnes -j"$(nproc)" target=libretro binary=library platform=windows local=false openmp=false \
  compiler=x86_64-w64-mingw32-g++-posix flags.cpp="-x c++ -std=gnu++17"
x86_64-w64-mingw32-strip bsnes/out/bsnes_libretro.dll
cp bsnes/out/bsnes_libretro.dll "$here/bsnes_libretro.dll"
x86_64-w64-mingw32-objdump -p "$here/bsnes_libretro.dll" | grep "DLL Name" # Only what every Windows has: KERNEL32 and msvcrt.
