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
grep -q '^        wait_for_vblank_handled();' ui/libretro.c || sed -i 's/^        GLuint tex = nv2a_get_framebuffer_surface();/        wait_for_vblank_handled();\n&/' ui/libretro.c; [ $(grep -c '^        wait_for_vblank_handled();' ui/libretro.c) = 1 ]
# The first of the two sound processors writes a block in eight parts, and the second reads a block at every eighth. Which part it was is not in a saved state,
# and neither is the count of samples that games read, so after loading one the second mostly read a block that was half written, and all sound had a seam 187 times a second. Now it is kept in registers
# that games can not reach. For states without it the second starts again right when a block is full.
python3 - << 'SOUND'
def change(path, pairs):
    text = open(path).read()
    if 'part_unknown' in text: return
    for old, new in pairs:
        assert text.count(old) == 1, old
        text = text.replace(old, new)
    open(path, 'w').write(text)
apu = 'hw/xbox/mcpx/apu/'
change(apu + 'apu_int.h', [('    int ep_frame_div;\n', '    int ep_frame_div;\n    bool part_unknown;\n')])
change(apu + 'apu.c', [
    ('            dsp_sync_to_vm(d->ep.dsp);\n        }\n', '            dsp_sync_to_vm(d->ep.dsp);\n        }\n        d->regs[1] = 0x45500001;\n        d->regs[2] = d->ep_frame_div;\n'),
    ('            dsp_sync_from_vm(d->ep.dsp);\n        }\n', """            dsp_sync_from_vm(d->ep.dsp);
        }
        if (d->regs[1] == 0x45500001) {
            d->ep_frame_div = d->regs[2];
            d->part_unknown = false;
        }
"""),
    ('    mcpx_apu_reset_locked(d);\n    qemu_mutex_unlock(&d->lock);\n    return 0;', '    mcpx_apu_reset_locked(d);\n    d->part_unknown = true;\n    qemu_mutex_unlock(&d->lock);\n    return 0;')])
change(apu + 'dsp/gp_ep.c', [
    ('        d->ep_frame_div = 0; /* FIXME', '        d->part_unknown = false;\n        d->ep_frame_div = 0; /* FIXME'),
    ('void mcpx_apu_dsp_frame(', """static uint32_t gp_written(MCPXAPUState *d, int index)
{
    return GET_MASK(d->regs[NV_PAPU_GPOFCUR0 + 0x10 * index], NV_PAPU_GPOFCUR0_VALUE);
}

/* From how far the GP is in its ring, and how much it wrote just now. */
static void find_part(MCPXAPUState *d, const uint32_t *before)
{
    for (int i = 0; i < GP_OUTPUT_FIFO_COUNT; i++) {
        uint32_t base = GET_MASK(d->regs[NV_PAPU_GPOFBASE0 + 0x10 * i], NV_PAPU_GPOFBASE0_VALUE);
        uint32_t end = GET_MASK(d->regs[NV_PAPU_GPOFEND0 + 0x10 * i], NV_PAPU_GPOFEND0_VALUE);
        uint32_t cur = gp_written(d, i);
        if (end <= base || cur < base || cur >= end || before[i] < base || before[i] >= end) {
            continue;
        }
        uint32_t ring = end - base, step = (cur + ring - before[i]) % ring;
        if (step && ring % (8 * step) == 0 && (cur - base) % step == 0) {
            d->ep_frame_div = (d->ep_frame_div | 7) + 1 + (cur - base) / step % 8;
            d->part_unknown = false;
            return;
        }
    }
}

void mcpx_apu_dsp_frame("""),
    ('    /* Run GP */\n', '    uint32_t before[GP_OUTPUT_FIFO_COUNT];\n    for (int i = 0; i < GP_OUTPUT_FIFO_COUNT; i++) {\n        before[i] = gp_written(d, i);\n    }\n\n    /* Run GP */\n'),
    ('    /* Run EP */\n', '    if (d->part_unknown) {\n        find_part(d, before);\n    }\n\n    /* Run EP */\n')])
SOUND
ver=$(sed -n "s/^project('dsp56300', version: '\(.*\)')/\1/p" subprojects/dsp56300/meson.build); a=dsp56300-$ver-x86_64-pc-windows-gnu.tar.gz
[ -f subprojects/dsp56300/$a ] || python3 -c "import sys, urllib.request; urllib.request.urlretrieve(sys.argv[1], sys.argv[2])" https://github.com/mborgerson/dsp56300/releases/download/v$ver/$a subprojects/dsp56300/$a
export AR=$CROSSAR
./configure --extra-cflags="-DXBOX=1 -Wno-error -I/opt/glslang/include" --extra-ldflags="-L/opt/glslang/lib" --target-list=i386-softmmu --cross-prefix=$CROSSPREFIX --static -Dlibretro=true
ninja -C build xemu_libretro.dll
cp build/xemu_libretro.dll /work/; ${CROSSPREFIX}strip --strip-unneeded /work/xemu_libretro.dll; ls -la /work/*.dll; ${CROSSPREFIX}objdump -p /work/xemu_libretro.dll | grep 'DLL Name' | sort -u
echo BUILT
