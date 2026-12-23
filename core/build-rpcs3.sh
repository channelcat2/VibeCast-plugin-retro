#!/bin/bash
# Builds the emulator of the PlayStation 3, core/rpcs3_libretro.dll. GPL 2.
# Runs in the CLANG64 shell of MSYS2 (https://www.msys2.org), with the packages that .github/workflows of rpcs3-libretro names:
#   MSYSTEM=CLANG64 bash -l core/build-rpcs3.sh
# The result is then in core/build/rpcs3/artifacts.
set -e
cd "$(dirname "$0")"; mkdir -p build/home; cd build
# Its script writes git settings, which belong in here and not in yours.
export HOME=$PWD/home; export USERPROFILE="$(cygpath -w "$HOME")" CCACHE_DIR=$HOME/ccache
git config --global core.longpaths true; git config --global core.autocrlf false
[ -d rpcs3 ] || git clone -q --filter=blob:none https://github.com/WizzardSK/rpcs3-libretro.git rpcs3
cd rpcs3; git checkout -q -f b21dfcafec286cf0919e2bc59611ac50cf091c1a
git apply ../../patches/rpcs3.patch
sh .ci/build-windows-clang-libretro.sh
