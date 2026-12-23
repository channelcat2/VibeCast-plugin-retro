#!/bin/bash
# Builds the emulator of the Xbox, core/xemu_libretro.dll. GPL 2.
# Runs inside the image that xemu itself is built in for Windows (ghcr.io/xemu-project/xemu-win64-toolchain-gcc:sha-18018f1), with a folder for the work:
#   docker run --rm -v "$PWD/core/build:/work" -v "$PWD/core/build-xemu.sh:/build.sh" ghcr.io/xemu-project/xemu-win64-toolchain-gcc:sha-18018f1 bash /build.sh
# The result is then in core/build.
set -e; export TAR_OPTIONS=--no-same-owner
git config --global --add safe.directory "*"
cd /work
if [ ! -f /opt/glslang/lib/libSPIRV-Tools.a ]; then
[ -d glslang ] || git clone --quiet --depth 1 -b 15.4.0 https://github.com/KhronosGroup/glslang.git
cd glslang; python3 update_glslang_sources.py
${CROSSPREFIX}cmake -S . -B build -G Ninja -DCMAKE_BUILD_TYPE=Release -DCMAKE_INSTALL_PREFIX=/opt/glslang -DBUILD_SHARED_LIBS=OFF -DENABLE_OPT=ON -DENABLE_GLSLANG_BINARIES=OFF -DGLSLANG_TESTS=OFF -DBUILD_TESTING=OFF -DSPIRV_SKIP_TESTS=ON -DSPIRV_SKIP_EXECUTABLES=ON -DSPIRV_TOOLS_BUILD_STATIC=ON
${CROSSPREFIX}cmake --build build -j32; ${CROSSPREFIX}cmake --install build
cd /opt/glslang/lib; [ -f libSPIRV-Tools.a ] || cp libSPIRV-Tools-static.a libSPIRV-Tools.a
cp -a /opt/glslang/lib/*.a "$(dirname "$(${CROSSPREFIX}gcc -print-file-name=libkernel32.a)")/"
fi
cd /work; [ -d xemu ] || git clone --quiet --filter=blob:none https://github.com/WizzardSK/xemu-libretro.git xemu
cd xemu; git checkout -q bd8d32c7ca8e721abc2d362e17d90f4dea0a448b
# With OpenGL the picture was taken before the game had handled the refresh, so it came one refresh late, or twice. Now it waits as it does with Vulkan.
sed -i 's/^        GLuint tex = nv2a_get_framebuffer_surface();/        wait_for_vblank_handled();\n&/' ui/libretro.c; [ $(grep -c '^        wait_for_vblank_handled();' ui/libretro.c) = 1 ]
ver=$(sed -n "s/^project('dsp56300', version: '\(.*\)')/\1/p" subprojects/dsp56300/meson.build); a=dsp56300-$ver-x86_64-pc-windows-gnu.tar.gz
[ -f subprojects/dsp56300/$a ] || python3 -c "import sys, urllib.request; urllib.request.urlretrieve(sys.argv[1], sys.argv[2])" https://github.com/mborgerson/dsp56300/releases/download/v$ver/$a subprojects/dsp56300/$a
export AR=$CROSSAR
./configure --extra-cflags="-DXBOX=1 -Wno-error -I/opt/glslang/include" --extra-ldflags="-L/opt/glslang/lib" --target-list=i386-softmmu --cross-prefix=$CROSSPREFIX --static -Dlibretro=true
ninja -C build xemu_libretro.dll
cp build/xemu_libretro.dll /work/; ${CROSSPREFIX}strip --strip-unneeded /work/xemu_libretro.dll; ls -la /work/*.dll; ${CROSSPREFIX}objdump -p /work/xemu_libretro.dll | grep 'DLL Name' | sort -u
echo BUILT
